using TicketFlow.Application.Catalog;
using TicketFlow.Infrastructure.Caching;

namespace TicketFlow.Infrastructure.Catalog;

// Decorator keeps read-model SQL independent of cache policy; the extra hop is its explicit cost.
public sealed class CachedEventCatalog(IEventCatalog inner, RedisReadCache cache) : IEventCatalog, ICatalogInvalidation
{
    // Event lifecycle is authoritative even when Redis is unavailable or a prior cache entry survives.
    public Task<EventDetails?> FindAsync(Guid eventId, CancellationToken cancellationToken)
        => inner.FindAsync(eventId, cancellationToken);

    public async Task<SeatMap?> SeatsAsync(Guid eventId, CancellationToken cancellationToken)
        => await inner.FindAsync(eventId, cancellationToken) is null ? null
            : await cache.GetAsync(Group(eventId), "seats", TimeSpan.FromSeconds(2), ct => inner.SeatsAsync(eventId, ct), cancellationToken);

    public Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken)
        => cache.InvalidateAsync(Group(eventId), cancellationToken);

    private static string Group(Guid eventId) => "event:" + eventId.ToString("D");
}
