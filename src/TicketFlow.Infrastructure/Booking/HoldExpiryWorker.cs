using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Booking;

public sealed class HoldExpiryWorker(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock)
{
    public async Task<int> ExpireBatchAsync(CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var ids = await db.Holds.Where(x => x.Status == HoldStatus.Active && x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt).Select(x => x.Id).Take(50).ToListAsync(ct);
        var expired = 0;
        foreach (var id in ids) if (await ExpireAsync(id, ct)) expired++;
        return expired;
    }

    public async Task<bool> ExpireAsync(HoldId id, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var group = await db.Orders.AsNoTracking().Include(x => x.Seats)
            .SingleOrDefaultAsync(x => x.Seats.Any(line => line.HoldId == id), ct);
        if (group is not null) return await ExpireOrderAsync(group, ct);
        var identity = await db.Holds.Where(x => x.Id == id).Select(x => new { x.SeatId }).SingleOrDefaultAsync(ct);
        if (identity is null) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Payment uses the same seat-first lock order. Reload the hold after acquiring inventory ownership.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Seats WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id={identity.SeatId.Value}", ct);
        var hold = await db.Holds.SingleAsync(x => x.Id == id, ct);
        var now = clock.GetUtcNow();
        if (hold.Status != HoldStatus.Active || hold.ExpiresAt > now) return false;
        var seat = await db.Seats.SingleAsync(x => x.Id == hold.SeatId, ct);
        var order = await db.Orders.SingleOrDefaultAsync(x => x.HoldId == id, ct);
        if (order is { Status: OrderStatus.Paid }) return false;
        if (seat.ActiveHoldId == hold.Id) seat.Release(hold.Id);
        hold.Release(hold.CustomerId);
        if (order is { Status: OrderStatus.Pending }) order.Expire(now);
        db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(hold.EventId.Value, hold.SeatId.Value), now));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
    private async Task<bool> ExpireOrderAsync(Order identity, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var line in identity.Seats.OrderBy(x => x.SeatId.Value))
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Seats WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id={line.SeatId.Value}", ct);
        var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == identity.Id, ct);
        var now = clock.GetUtcNow();
        if (order.Status != OrderStatus.Pending || now < order.ExpiresAt) return false;
        foreach (var line in order.Seats)
        {
            var hold = await db.Holds.SingleAsync(x => x.Id == line.HoldId, ct);
            var seat = await db.Seats.SingleAsync(x => x.Id == line.SeatId, ct);
            if (hold.Status != HoldStatus.Active) continue;
            if (seat.ActiveHoldId == hold.Id) seat.Release(hold.Id);
            hold.Release(hold.CustomerId);
            db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, seat.Id.Value), now));
        }
        order.Expire(now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

}
