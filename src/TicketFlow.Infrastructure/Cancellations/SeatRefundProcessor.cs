using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Messaging;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed partial class RefundProcessor
{
    public async Task ProcessSeatAsync(OrderId orderId, SeatId seatId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        SeatCancellationRecord? record;
        await using (var claim = await db.Database.BeginTransactionAsync(ct))
        {
            record = await db.Set<SeatCancellationRecord>().FromSqlInterpolated($"SELECT * FROM dbo.SeatCancellations WITH (UPDLOCK,ROWLOCK) WHERE OrderId={orderId.Value} AND SeatId={seatId.Value}").SingleOrDefaultAsync(ct);
            var now = clock.GetUtcNow();
            if (record is null || record.LeaseCleanupAt != null || record.RetryAt > now) return;
            record.RetryAt = now.AddSeconds(60); record.Attempts++;
            await db.SaveChangesAsync(ct); await claim.CommitAsync(ct);
        }
        try
        {
            if (record.CompletedAt is null)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                await payments.RefundSeatAsync(record.Id, orderId, seatId, Money.Create(record.RefundAmount, record.Currency).Value, new PaymentReceipt(record.PaymentReference!), deadline.Token);
                await CompleteSeatAsync(orderId, seatId, ct);
            }
            if (leases is not null)
            {
                var line = await db.Set<OrderSeat>().AsNoTracking().SingleAsync(x => x.OrderId == orderId && x.SeatId == seatId, ct);
                await leases.ReleaseAsync(seatId, line.HoldId, ct);
            }
            await db.Entry(record).ReloadAsync(ct);
            record.LeaseCleanupAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Seat refund {RefundId} attempt {Attempt} will be retried", record.Id, record.Attempts);
            await db.Entry(record).ReloadAsync(ct);
            record.RetryAt = clock.GetUtcNow().AddSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(record.Attempts - 1, 6))));
            await db.SaveChangesAsync(ct);
        }
    }
    private async Task CompleteSeatAsync(OrderId id, SeatId seatId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleAsync(x => x.Id == id, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SqlCancellationStore.LockAsync(db, identity, ct);
        var record = await db.Set<SeatCancellationRecord>().SingleAsync(x => x.OrderId == id && x.SeatId == seatId, ct);
        if (record.CompletedAt != null) return;
        var order = await db.Orders.SingleAsync(x => x.Id == id, ct);
        if (order.Status != OrderStatus.Paid || await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == id, ct) ||
            await db.Set<SeatAdmissionRecord>().AnyAsync(x => x.OrderId == id && x.SeatId == seatId, ct) ||
            await db.Set<CancellationRecord>().AnyAsync(x => x.OrderId == id, ct))
            throw new InvalidOperationException("Seat refund requires reconciliation.");
        var seat = await db.Seats.SingleAsync(x => x.Id == seatId, ct);
        if (!seat.ReleaseSale(id).IsSuccess) throw new InvalidOperationException("Sold inventory ownership changed.");
        var now = clock.GetUtcNow();
        record.CompletedAt = now; record.RefundReference = "sim-seat-refund-" + record.Id.ToString("N");
        db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, seatId.Value), now));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
