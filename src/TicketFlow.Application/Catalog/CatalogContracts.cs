namespace TicketFlow.Application.Catalog;

public sealed record EventDetails(Guid Id, string Slug, string Title, string Venue, DateTimeOffset StartsAt);
public sealed record SeatView(Guid Id, string Label, string Tier, decimal Amount, string Currency, string Status, DateTimeOffset? HoldExpiresAt, string Revision = "");
public sealed record SeatMap(Guid EventId, IReadOnlyList<SeatView> Seats);

public interface IEventCatalog
{
    Task<EventDetails?> FindAsync(Guid eventId, CancellationToken cancellationToken);
    Task<SeatMap?> SeatsAsync(Guid eventId, CancellationToken cancellationToken);
}

public interface ICatalogInvalidation
{
    Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken);
}
