using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Realtime;

public sealed class SeatRealtimePublisher(IDbContextFactory<TicketFlowDbContext> contexts, IHubContext<SeatHub, ISeatClient> hub, TimeProvider clock)
{
    public async Task PublishAsync(SeatChangedV1 message, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var seat = await db.Seats.Where(x => x.Id == new SeatId(message.SeatId) && x.EventId == new EventId(message.EventId))
            .Select(x => new { x.Id, x.Label, x.Tier, x.Price.Amount, x.Price.Currency, x.SoldOrderId, x.HoldExpiresAt, Version = EF.Property<byte[]>(x, "RowVersion") })
            .SingleOrDefaultAsync(ct);
        if (seat is null) return;
        var now = clock.GetUtcNow();
        var status = seat.SoldOrderId is not null ? "Sold" : seat.HoldExpiresAt > now ? "Held" : "Available";
        var change = new SeatChange(message.EventId, new SeatView(seat.Id.Value, seat.Label, seat.Tier, seat.Amount, seat.Currency,
            status, seat.HoldExpiresAt, Convert.ToHexString(seat.Version)), now);
        // Reloading current inventory plus a rowversion makes replayed/out-of-order notifications safe to merge.
        await hub.Clients.Group(SeatHub.Group(message.EventId)).SeatChanged(change).WaitAsync(ct);
    }
}
