using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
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
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        HoldId? leaseAttempt = null;
        var committed = false;
        try
        {
            await LockRequestAsync(db, command.CustomerId, command.IdempotencyKey, HoldOperation, cancellationToken);
            var request = command.EventId + "/" + command.SeatId;
            var replay = await FindRequestAsync(db, command.CustomerId, command.IdempotencyKey, HoldOperation, cancellationToken);
            if (replay is not null)
            {
                if (replay.Request != request) return Conflict();
                return await ReadOrderAsync(db, new OrderId(replay.OrderId), command.CustomerId, cancellationToken);
            }
            if (mode == ReservationMode.Pessimistic) await LockSeatAsync(db, command.SeatId, cancellationToken);
            var now = clock.GetUtcNow();
            var show = await db.Events.SingleOrDefaultAsync(x => x.Id == command.EventId, cancellationToken);
            if (show is null || show.Status != EventStatus.Published || show.StartsAt <= now)
                return Result<BookingReceipt>.Failure("event.unavailable", "This event is not open for booking.");
            var seat = await db.Seats.SingleOrDefaultAsync(x => x.Id == command.SeatId && x.EventId == command.EventId, cancellationToken);
            if (seat is null) return Result<BookingReceipt>.Failure("seat.not_found", "The seat was not found in this event.");
            var hold = Hold.Create(command.EventId, command.SeatId, command.CustomerId, now).Value;
            var reserved = seat.Reserve(hold, now);
            if (!reserved.IsSuccess) return Result<BookingReceipt>.Failure(reserved.Error!);
            if (mode == ReservationMode.RedisTtl)
            {
                if (leases is null) throw new InvalidOperationException("Redis TTL strategy requires RedisSeatLeases.");
                leaseAttempt = hold.Id;
                if (!await leases.AcquireAsync(seat.Id, hold.Id, Hold.Duration, cancellationToken))
                    return Result<BookingReceipt>.Failure("seat.unavailable", "Another customer just reserved this seat.");
            }
            var order = Order.Start(hold, seat, command.CustomerId, now).Value;
            db.AddRange(hold, order, NewRequest(command.CustomerId, command.IdempotencyKey, HoldOperation, request, order.Id, now));
            db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(command.EventId.Value, command.SeatId.Value), now));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
            return Result<BookingReceipt>.Success(ToReceipt(order));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<BookingReceipt>.Failure("seat.unavailable", "Another customer just reserved this seat.");
        }
        catch (SqlException error) when (error.Number is 1205 or 1222 or 51002)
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
            if (!committed && leaseAttempt is { } holdId && leases is not null)
            {
                // An ambiguous/cancelled Redis SET is cleaned up with its ownership token. TTL is the final fallback.
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                try { await leases.ReleaseAsync(command.SeatId, holdId, cleanup.Token); }
                catch (RedisException) { /* The ten-minute TTL bounds an abandoned lease. */ }
                catch (OperationCanceledException) { /* Cleanup has a bounded budget independent of the caller. */ }
            }
        }
    }

    public async Task<Result<BookingReceipt>> BeginPaymentAsync(OrderId orderId, CustomerId customerId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockRequestAsync(db, customerId, idempotencyKey, PaymentOperation, cancellationToken);
        var replay = await FindRequestAsync(db, customerId, idempotencyKey, PaymentOperation, cancellationToken);
        if (replay is not null && replay.Request != orderId.ToString()) return Conflict();
        var order = await db.Orders.SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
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
        // Read only the seat identity first. After acquiring its lock, reload the order to avoid stale tracking.
        var identity = await db.Orders.Where(x => x.Id == orderId && x.CustomerId == customerId)
            .Select(x => new { x.SeatId }).SingleOrDefaultAsync(cancellationToken);
        if (identity is null) return MissingOrder();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockSeatAsync(db, identity.SeatId, cancellationToken);
        var order = await db.Orders.SingleAsync(x => x.Id == orderId && x.CustomerId == customerId, cancellationToken);
        if (order.Status == OrderStatus.Paid)
            return order.PaymentReference == reference ? Result<BookingReceipt>.Success(ToReceipt(order)) : Conflict();
        var seat = await db.Seats.SingleAsync(x => x.Id == order.SeatId, cancellationToken);
        var hold = await db.Holds.SingleAsync(x => x.Id == order.HoldId, cancellationToken);
        var now = clock.GetUtcNow();
        var sold = seat.Sell(hold, order.Id, customerId, now);
        if (!sold.IsSuccess) return Result<BookingReceipt>.Failure(sold.Error!);
        var paid = order.Pay(reference, now);
        if (!paid.IsSuccess) return Result<BookingReceipt>.Failure(paid.Error!);
        var consumed = hold.Consume(customerId, now);
        if (!consumed.IsSuccess) return Result<BookingReceipt>.Failure(consumed.Error!);
        db.Add(OutboxMessage.Create(EventKinds.OrderPaid, new OrderPaidV1(order.Id.Value, order.EventId.Value,
            order.SeatId.Value, order.CustomerId.Value, order.Total.Amount, order.Total.Currency, now), now));
        db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, order.SeatId.Value), now));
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
        var order = await db.Orders.SingleOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId, ct);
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
        => new(order.Id.Value, order.HoldId.Value, order.SeatId.Value, order.ExpiresAt, order.Total.Amount, order.Total.Currency, order.Status.ToString());

    private static Result<BookingReceipt> Conflict() => Result<BookingReceipt>.Failure("idempotency.conflict", "This idempotency key was already used for a different request.");
    private static Result<BookingReceipt> MissingOrder() => Result<BookingReceipt>.Failure("order.not_found", "The order was not found.");
}
