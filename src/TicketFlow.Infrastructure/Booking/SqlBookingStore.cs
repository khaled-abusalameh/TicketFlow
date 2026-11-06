using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Cancellations;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using RedisException = StackExchange.Redis.RedisException;

namespace TicketFlow.Infrastructure.Booking;

public sealed class SqlBookingStore(
    IDbContextFactory<TicketFlowDbContext> contextFactory,
    TimeProvider clock,
    ReservationMode mode = ReservationMode.Pessimistic,
    RedisSeatLeases? leases = null) : IBookingStore
{
    private const string HoldOperation = "hold";
    private const string PaymentOperation = "payment";
    private const int LockTimeoutMilliseconds = 5_000;

    public async Task<Result<BookingReceipt>> HoldAsync(HoldCommand command, CancellationToken cancellationToken)
    {
        var ids = (command.SeatIds ?? [command.SeatId]).OrderBy(x => x.Value).ToArray();
        if (ids.Length is < 1 or > Order.MaximumSeats || ids.Any(x => x.Value == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            return Result<BookingReceipt>.Failure("booking.validation", "Choose 1–10 distinct seats.");
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var leaseAttempts = new List<(SeatId Seat, HoldId Hold)>();
        var committed = false;
        try
        {
            await EventLifecycleLock.SharedAsync(db, command.EventId, cancellationToken);
            await LockRequestAsync(db, command.CustomerId, command.IdempotencyKey, HoldOperation, cancellationToken);
            var canonical = command.EventId + "/" + string.Join(",", ids.Select(x => x.ToString()));
            var request = ids.Length == 1 ? canonical : "group/" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
            var replay = await FindRequestAsync(db, command.CustomerId, command.IdempotencyKey, HoldOperation, cancellationToken);
            if (replay is not null)
            {
                if (replay.Request != request) return Conflict();
                return await ReadOrderAsync(db, new OrderId(replay.OrderId), command.CustomerId, cancellationToken);
            }
            if (mode == ReservationMode.Pessimistic)
                foreach (var id in ids) await LockSeatAsync(db, id, cancellationToken);
            var now = clock.GetUtcNow();
            var show = await db.Events.SingleOrDefaultAsync(x => x.Id == command.EventId, cancellationToken);
            if (show is null || show.Status != EventStatus.Published || show.StartsAt <= now)
                return Result<BookingReceipt>.Failure("event.unavailable", "This event is not open for booking.");
            var selection = new List<(Hold Hold, Seat Seat)>();
            foreach (var id in ids)
            {
                var seat = await db.Seats.SingleOrDefaultAsync(x => x.Id == id && x.EventId == command.EventId, cancellationToken);
                if (seat is null) return Result<BookingReceipt>.Failure("seat.not_found", "Every seat must belong to this event.");
                var hold = Hold.Create(command.EventId, id, command.CustomerId, now).Value;
                var reserved = seat.Reserve(hold, now);
                if (!reserved.IsSuccess) return Result<BookingReceipt>.Failure(reserved.Error!);
                if (mode == ReservationMode.RedisTtl)
                {
                    if (leases is null) throw new InvalidOperationException("Redis TTL strategy requires RedisSeatLeases.");
                    leaseAttempts.Add((id, hold.Id));
                    if (!await leases.AcquireAsync(id, hold.Id, Hold.Duration, cancellationToken))
                        return Result<BookingReceipt>.Failure("seat.unavailable", "A selected seat is no longer available. No seats were reserved.");
                }
                selection.Add((hold, seat));
            }
            var started = Order.StartGroup(selection, command.CustomerId, now);
            if (!started.IsSuccess) return Result<BookingReceipt>.Failure(started.Error!);
            var order = started.Value;
            db.Add(order);
            db.Add(NewRequest(command.CustomerId, command.IdempotencyKey, HoldOperation, request, order.Id, now));
            foreach (var (hold, seat) in selection)
            {
                db.Add(hold);
                db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(command.EventId.Value, seat.Id.Value), now));
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
            return Result<BookingReceipt>.Success(ToReceipt(order));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<BookingReceipt>.Failure("seat.unavailable", "Another customer just reserved this seat.");
        }
        catch (SqlException error) when (error.Number is 1205 or 1222 or 51002 or 51003)
        {
            return Result<BookingReceipt>.Failure("booking.busy", "Booking is busy. Retry with the same idempotency key.");
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 1205 or 1222 })
        {
            return Result<BookingReceipt>.Failure("booking.busy", "Booking is busy. Retry with the same idempotency key.");
        }
        catch (RedisException)
        {
            return Result<BookingReceipt>.Failure("booking.unavailable", "Reservations are temporarily unavailable. Retry with the same key.");
        }
        finally
        {
            if (!committed && leases is not null)
            {
                // An ambiguous/cancelled Redis SET is cleaned up with its ownership token. TTL is the final fallback.
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                foreach (var attempt in leaseAttempts)
                {
                    try { await leases.ReleaseAsync(attempt.Seat, attempt.Hold, cleanup.Token); }
                    catch (RedisException) { /* TTL bounds an abandoned lease. */ }
                    catch (OperationCanceledException) { /* Bounded cleanup independent of caller. */ }
                }
            }
        }
    }

    public async Task<Result<BookingReceipt>> BeginPaymentAsync(OrderId orderId, CustomerId customerId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var identity = await db.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
        if (identity is null) return MissingOrder();
        await EventLifecycleLock.SharedAsync(db, identity.EventId, cancellationToken);
        if (!await db.Events.AnyAsync(x => x.Id == identity.EventId && x.Status == EventStatus.Published, cancellationToken))
            return Result<BookingReceipt>.Failure("event.unavailable", "This event is closed for payment.");
        await LockRequestAsync(db, customerId, idempotencyKey, PaymentOperation, cancellationToken);
        var replay = await FindRequestAsync(db, customerId, idempotencyKey, PaymentOperation, cancellationToken);
        if (replay is not null && replay.Request != orderId.ToString()) return Conflict();
        var order = await db.Orders.Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
        if (order is null) return MissingOrder();
        if (order.Status != OrderStatus.Paid && (order.Status != OrderStatus.Pending || clock.GetUtcNow() >= order.ExpiresAt))
            return Result<BookingReceipt>.Failure("order.expired", "The payment window has closed. Choose a seat again.");
        if (replay is null)
        {
            db.Add(NewRequest(customerId, idempotencyKey, PaymentOperation, orderId.ToString(), orderId, clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return Result<BookingReceipt>.Success(ToReceipt(order));
    }

    public async Task<Result<BookingReceipt>> CompletePaymentAsync(OrderId orderId, CustomerId customerId, string reference, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        // All inventory writers lock the complete group in the same deterministic order.
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats)
            .SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
        if (identity is null) return MissingOrder();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await EventLifecycleLock.SharedAsync(db, identity.EventId, cancellationToken);
        foreach (var line in identity.Seats.OrderBy(x => x.SeatId.Value)) await LockSeatAsync(db, line.SeatId, cancellationToken);
        var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
        // A concurrent retry of an already committed charge must not trigger whole-charge
        // compensation after the event worker has begun its remaining-seat refunds.
        if (order.PaidAt is not null)
            return order.PaymentReference == reference ? Result<BookingReceipt>.Success(ToReceipt(order)) : Conflict();
        if (!await db.Events.AnyAsync(x => x.Id == identity.EventId && x.Status == EventStatus.Published, cancellationToken))
            return Result<BookingReceipt>.Failure("event.unavailable", "This event is closed for payment.");
        var now = clock.GetUtcNow();
        var paid = order.Pay(reference, now);
        if (!paid.IsSuccess) return Result<BookingReceipt>.Failure(paid.Error!);
        foreach (var line in order.Seats.OrderBy(x => x.SeatId.Value))
        {
            var seat = await db.Seats.SingleAsync(x => x.Id == line.SeatId, cancellationToken);
            var hold = await db.Holds.SingleAsync(x => x.Id == line.HoldId, cancellationToken);
            var sold = seat.Sell(hold, order.Id, customerId, now);
            if (!sold.IsSuccess) return Result<BookingReceipt>.Failure(sold.Error!);
            var consumed = hold.Consume(customerId, now);
            if (!consumed.IsSuccess) return Result<BookingReceipt>.Failure(consumed.Error!);
            db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, seat.Id.Value), now));
        }
        db.Add(OutboxMessage.Create(EventKinds.OrderPaid, new OrderPaidV1(order.Id.Value, order.EventId.Value,
            order.SeatId.Value, order.CustomerId.Value, order.Total.Amount, order.Total.Currency, now), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<BookingReceipt>.Success(ToReceipt(order));
    }

    public async Task<Result<BookingReceipt>> GetOrderAsync(OrderId orderId, CustomerId customerId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReadOrderAsync(db, orderId, customerId, cancellationToken);
    }

    private static async Task<Result<BookingReceipt>> ReadOrderAsync(TicketFlowDbContext db, OrderId orderId, CustomerId customerId, CancellationToken ct)
    {
        var order = await db.Orders.Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, ct);
        return order is null ? MissingOrder() : Result<BookingReceipt>.Success(ToReceipt(order));
    }

    private static Task<IdempotencyRecord?> FindRequestAsync(TicketFlowDbContext db, CustomerId customerId, Guid key, string operation, CancellationToken ct)
        => db.Set<IdempotencyRecord>().SingleOrDefaultAsync(x => x.CustomerId == customerId.Value && x.Key == key && x.Operation == operation, ct);

    private static Task<int> LockSeatAsync(TicketFlowDbContext db, SeatId seatId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Seats WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id = {seatId.Value}", ct);

    private static Task<int> LockRequestAsync(TicketFlowDbContext db, CustomerId customerId, Guid key, string operation, CancellationToken ct)
    {
        var resource = $"ticketflow:{operation}:{customerId}:{key:D}";
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout={LockTimeoutMilliseconds}; IF @result < 0 THROW 51002, 'Idempotency lock timeout', 1;", ct);
    }

    private static IdempotencyRecord NewRequest(CustomerId customerId, Guid key, string operation, string request, OrderId orderId, DateTimeOffset now)
        => new() { CustomerId = customerId.Value, Key = key, Operation = operation, Request = request, OrderId = orderId.Value, CreatedAt = now };

    private static BookingReceipt ToReceipt(Order order)
        => new(order.Id.Value, order.HoldId.Value, order.SeatId.Value, order.ExpiresAt, order.Total.Amount, order.Total.Currency, order.Status.ToString())
        { Seats = order.Seats.OrderBy(x => x.Label).Select(x => new BookedSeat(x.SeatId.Value, x.Label, x.Tier, x.Price.Amount, x.Price.Currency)).ToArray() };

    private static Result<BookingReceipt> Conflict() => Result<BookingReceipt>.Failure("idempotency.conflict", "This idempotency key was already used for a different request.");
    private static Result<BookingReceipt> MissingOrder() => Result<BookingReceipt>.Failure("order.not_found", "The order was not found.");
}
