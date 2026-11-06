using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Cancellations;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed partial class SqlCancellationStore
{
    private static CancellationView SeatView(SeatCancellationRecord record) => new(record.CompletedAt is null ? "RefundPending" : "Refunded",
        record.RefundAmount, record.Currency, record.Reason, record.RequestedAt, record.CompletedAt, record.RefundReference);
    public async Task<Result<BookingManagement>> RequestSeatAsync(Guid actor, Guid orderId, Guid seatId, Guid key, string reason, CancellationToken ct)
    {
        if (key == Guid.Empty || seatId == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 5 or > 300)
            return Result<BookingManagement>.Failure("cancellation.validation", "A seat, UUID request key and reason of 5–300 characters are required.");
        reason = reason.Trim();
        await using var db = await contexts.CreateDbContextAsync(ct);
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == new OrderId(orderId), ct);
        if (identity is null) return Missing();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Shared', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            await EventLifecycleLock.SharedAsync(db, identity.EventId, ct);
            var resource = "ticketflow:cancel:" + actor + ":" + key;
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            await LockAsync(db, identity, ct);
            var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == identity.Id, ct);
            var show = await db.Events.SingleAsync(x => x.Id == order.EventId, ct);
            var operational = await OperatorAsync(db, actor, show, ct);
            if (order.CustomerId != new CustomerId(actor) && !operational) return Missing();
            if (show.Status == EventStatus.Cancelled) return Result<BookingManagement>.Failure("cancellation.closed", "Event cancellation is already processing the remaining refunds.");
            var line = order.Seats.SingleOrDefault(x => x.SeatId == new SeatId(seatId));
            if (line is null) return Missing();
            var replay = await db.Set<SeatCancellationRecord>().SingleOrDefaultAsync(x => x.ActorId == actor && x.RequestKey == key, ct);
            if ((replay is not null && (replay.OrderId != order.Id || replay.SeatId != line.SeatId || replay.Reason != reason)) ||
                await db.Set<CancellationRecord>().AnyAsync(x => x.ActorId == actor && x.RequestKey == key, ct))
                return Result<BookingManagement>.Failure("cancellation.conflict", "This request key belongs to a different cancellation intent.");
            if (await db.Set<SeatCancellationRecord>().AnyAsync(x => x.OrderId == order.Id && x.SeatId == line.SeatId, ct))
                return Result<BookingManagement>.Success(await ViewAsync(db, order, show, actor, operational, ct));
            if (await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct) ||
                await db.Set<SeatAdmissionRecord>().AnyAsync(x => x.OrderId == order.Id && x.SeatId == line.SeatId, ct))
                return Result<BookingManagement>.Failure("cancellation.admitted", "This seat has entered and cannot be cancelled or refunded.");
            if (!operational && show.StartsAt <= clock.GetUtcNow())
                return Result<BookingManagement>.Failure("cancellation.forbidden", "Customer cancellation closes when the event starts.");
            if (order.Status != OrderStatus.Paid || await db.Set<CancellationRecord>().AnyAsync(x => x.OrderId == order.Id, ct))
                return Result<BookingManagement>.Failure("cancellation.closed", "Only active paid seats support individual cancellation.");
            var now = clock.GetUtcNow();
            db.Add(new SeatCancellationRecord
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                SeatId = line.SeatId,
                ActorId = actor,
                RequestKey = key,
                Reason = reason,
                RefundAmount = line.Price.Amount,
                Currency = line.Price.Currency,
                PaymentReference = order.PaymentReference,
                RequestedAt = now,
                RetryAt = now
            });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Result<BookingManagement>.Success(await ViewAsync(db, order, show, actor, operational, ct));
        }
        catch (SqlException e) when (e.Number is 1205 or 1222 or 51003)
        { return Result<BookingManagement>.Failure("cancellation.busy", "Cancellation is busy. Retry the same request key."); }
    }
}
