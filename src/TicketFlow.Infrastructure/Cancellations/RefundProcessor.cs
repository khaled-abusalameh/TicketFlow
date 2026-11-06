using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
namespace TicketFlow.Infrastructure.Cancellations;

// Simulator-only refunds: OrderId is the stable provider key, including recovery after process death.
public sealed partial class RefundProcessor(IDbContextFactory<TicketFlowDbContext> contexts, IPaymentGateway payments,
    TimeProvider clock, ILogger<RefundProcessor> logger, RedisSeatLeases? leases = null)
{
    public async Task RunBatchAsync(CancellationToken ct)
    {
        await PrepareEventBatchAsync(ct);
        await using var db = await contexts.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var ids = await db.Set<CancellationRecord>().Where(x => x.LeaseCleanupAt == null && x.RetryAt <= now)
            .OrderBy(x => x.RetryAt).Select(x => x.OrderId).Take(20).ToListAsync(ct);
        foreach (var id in ids) await ProcessAsync(id, ct);
        var seats = await db.Set<SeatCancellationRecord>().Where(x => x.LeaseCleanupAt == null && x.RetryAt <= now)
            .OrderBy(x => x.RetryAt).Select(x => new { x.OrderId, x.SeatId }).Take(20).ToListAsync(ct);
        foreach (var seat in seats) await ProcessSeatAsync(seat.OrderId, seat.SeatId, ct);
    }
    public async Task ProcessAsync(OrderId id, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        CancellationRecord? record;
        await using (var claim = await db.Database.BeginTransactionAsync(ct))
        {
            record = await db.Set<CancellationRecord>().FromSqlInterpolated($"SELECT * FROM dbo.Cancellations WITH (UPDLOCK,ROWLOCK) WHERE OrderId={id.Value}").SingleOrDefaultAsync(ct);
            var now = clock.GetUtcNow();
            if (record is null || record.LeaseCleanupAt is not null || record.RetryAt > now) return;
            record.RetryAt = now.AddSeconds(60); record.Attempts++;
            await db.SaveChangesAsync(ct); await claim.CommitAsync(ct);
        }
        try
        {
            if (record.CompletedAt is null)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                await payments.RefundAsync(id, new PaymentReceipt(record.PaymentReference!), deadline.Token);
                await CompleteAsync(id, ct);
            }
            if (leases is not null)
            {
                var lines = await db.Set<OrderSeat>().AsNoTracking().Where(x => x.OrderId == id).ToListAsync(ct);
                foreach (var line in lines) await leases.ReleaseAsync(line.SeatId, line.HoldId, ct);
            }
            // Reload: CompleteAsync committed through its own context.
            await db.Entry(record).ReloadAsync(ct);
            record.LeaseCleanupAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Cancellation {OrderId} attempt {Attempt} will be retried", id.Value, record.Attempts);
            await db.Entry(record).ReloadAsync(ct);
            record.RetryAt = clock.GetUtcNow().AddSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(record.Attempts - 1, 6))));
            await db.SaveChangesAsync(ct);
        }
    }
    private async Task CompleteAsync(OrderId id, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleAsync(x => x.Id == id, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SqlCancellationStore.LockAsync(db, identity, ct);
        var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == id, ct);
        var record = await db.Set<CancellationRecord>().SingleAsync(x => x.OrderId == id, ct);
        if (record.CompletedAt is not null) return;
        if (order.Status != OrderStatus.RefundPending || (await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == id, ct) || await db.Set<SeatAdmissionRecord>().AnyAsync(x => x.OrderId == id, ct)))
            throw new InvalidOperationException("Cancellation requires reconciliation.");
        var reference = "sim-refund-" + id; var now = clock.GetUtcNow();
        foreach (var line in order.Seats)
        {
            var seat = await db.Seats.SingleAsync(x => x.Id == line.SeatId, ct);
            if (!seat.ReleaseSale(id).IsSuccess) throw new InvalidOperationException("Sold inventory ownership changed.");
            db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, seat.Id.Value), now));
        }
        if (!order.ConfirmRefund(reference).IsSuccess) throw new InvalidOperationException("Refund state changed.");
        record.CompletedAt = now; record.RefundReference = reference;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
