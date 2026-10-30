using TicketFlow.Application.Catalog;
using TicketFlow.Infrastructure.Caching;

namespace TicketFlow.Infrastructure.Catalog;

// Decorator keeps read-model SQL independent of cache policy; the extra hop is its explicit cost.
public sealed class CachedEventCatalog(IEventCatalog inner, RedisReadCache cache) : IEventCatalog, ICatalogInvalidation
{
    public Task<EventDetails?> FindAsync(Guid eventId, CancellationToken cancellationToken)
        => cache.GetAsync(Group(eventId), "details", TimeSpan.FromSeconds(60), ct => inner.FindAsync(eventId, ct), cancellationToken);

    public Task<SeatMap?> SeatsAsync(Guid eventId, CancellationToken cancellationToken)
        => cache.GetAsync(Group(eventId), "seats", TimeSpan.FromSeconds(2), ct => inner.SeatsAsync(eventId, ct), cancellationToken);

    public Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken)
        => cache.InvalidateAsync(Group(eventId), cancellationToken);

    private static string Group(Guid eventId) => "event:" + eventId.ToString("D");
}
