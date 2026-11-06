using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Messaging;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed partial class RefundProcessor
{
    private async Task PrepareEventBatchAsync(CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var items = await db.Set<EventCancellationItem>().AsNoTracking().Where(x => x.PreparedAt == null && x.RetryAt <= now)
            .OrderBy(x => x.RetryAt).Take(20).ToListAsync(ct);
        foreach (var item in items)
        {
            try { await PrepareEventOrderAsync(item.EventId, item.OrderId, ct); }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // No provider operation occurs during preparation. Retry the same durable item.
                await db.Set<EventCancellationItem>().Where(x => x.EventId == item.EventId && x.OrderId == item.OrderId && x.PreparedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, x => x.Attempts + 1)
                        .SetProperty(x => x.LastError, "Preparation will retry automatically.")
                        .SetProperty(x => x.RetryAt, clock.GetUtcNow().AddSeconds(30)), ct);
            }
        }
    }
    public async Task PrepareEventOrderAsync(EventId eventId, OrderId orderId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleAsync(x => x.Id == orderId && x.EventId == eventId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SqlCancellationStore.LockAsync(db, identity, ct);
        var item = await db.Set<EventCancellationItem>().SingleAsync(x => x.EventId == eventId && x.OrderId == orderId, ct);
        if (item.PreparedAt is not null) return;
        var job = await db.Set<EventCancellationRecord>().SingleAsync(x => x.EventId == eventId, ct);
        if (!await db.Events.AnyAsync(x => x.Id == eventId && x.Status == EventStatus.Cancelled, ct)) throw new InvalidOperationException("Cancellation requires reconciliation.");
        var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == orderId, ct);
        var whole = await db.Set<CancellationRecord>().AnyAsync(x => x.OrderId == orderId, ct);
        var now = clock.GetUtcNow();
        if (!whole && order.Status == OrderStatus.Paid)
        {
            var existing = await db.Set<SeatCancellationRecord>().Where(x => x.OrderId == orderId).Select(x => x.SeatId).ToListAsync(ct);
            foreach (var line in order.Seats.Where(x => !existing.Contains(x.SeatId)))
                db.Add(new SeatCancellationRecord
                {
                    Id = Guid.NewGuid(),
                    OrderId = orderId,
                    SeatId = line.SeatId,
                    ActorId = job.ActorId,
                    RequestKey = Guid.NewGuid(),
                    Reason = job.Reason,
                    RefundAmount = line.Price.Amount,
                    Currency = line.Price.Currency,
                    PaymentReference = order.PaymentReference,
                    RequestedAt = now,
                    RetryAt = now
                });
        }
        else if (!whole && order.Status == OrderStatus.Pending)
        {
            if (!order.Cancel().IsSuccess) throw new InvalidOperationException("Booking state changed.");
            foreach (var line in order.Seats)
            {
                var seat = await db.Seats.SingleAsync(x => x.Id == line.SeatId, ct);
                var hold = await db.Holds.SingleAsync(x => x.Id == line.HoldId, ct);
                if (seat.ActiveHoldId == hold.Id) seat.Release(hold.Id);
                if (hold.Status == HoldStatus.Active) hold.Release(hold.CustomerId);
                db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(eventId.Value, seat.Id.Value), now));
            }
            db.Add(new CancellationRecord { OrderId = orderId, ActorId = job.ActorId, RequestKey = Guid.NewGuid(), Reason = job.Reason, RefundAmount = 0, Currency = order.Total.Currency, RequestedAt = now, RetryAt = now, CompletedAt = now });
        }
        else if (!whole && order.Status == OrderStatus.RefundPending) throw new InvalidOperationException("Refund ledger missing.");
        item.PreparedAt = now; item.Attempts++; item.LastError = null;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
