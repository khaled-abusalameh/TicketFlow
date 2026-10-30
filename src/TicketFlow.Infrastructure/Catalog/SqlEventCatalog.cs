using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Catalog;

public sealed class SqlEventCatalog(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider? clock = null) : IEventCatalog
{
    public async Task<EventDetails?> FindAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Events.Where(x => x.Id == new EventId(eventId) && x.Status == EventStatus.Published)
            .Select(x => new EventDetails(x.Id.Value, x.Slug, x.Title, x.Venue, x.StartsAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<SeatMap?> SeatsAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var id = new EventId(eventId);
        if (!await db.Events.AnyAsync(x => x.Id == id && x.Status == EventStatus.Published, cancellationToken)) return null;
        // HoldExpiresAt is returned so clients can derive expiry against server time, including cached snapshots.
        var rows = await db.Seats.Where(x => x.EventId == id).OrderBy(x => x.Label)
            .Select(x => new { x.Id, x.Label, x.Tier, x.Price.Amount, x.Price.Currency, x.SoldOrderId, x.HoldExpiresAt, Version = EF.Property<byte[]>(x, "RowVersion") })
            .ToListAsync(cancellationToken);
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var seats = rows.Select(x => new SeatView(x.Id.Value, x.Label, x.Tier, x.Amount, x.Currency,
            x.SoldOrderId != null ? "Sold" : x.HoldExpiresAt > now ? "Held" : "Available", x.HoldExpiresAt, Convert.ToHexString(x.Version))).ToArray();
        return new SeatMap(eventId, seats);
    }
}
