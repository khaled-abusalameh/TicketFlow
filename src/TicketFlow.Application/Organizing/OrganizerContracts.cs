using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Organizing;

public sealed record SeatDraft(string Label, string Tier, decimal Amount, string Currency);
public sealed record EventDraft(string Slug, string Title, string Venue, DateTimeOffset StartsAt, IReadOnlyList<SeatDraft> Seats);
public sealed record EventOwner(Guid Id, Guid OrganizerId);

public interface IOrganizerStore
{
    Task<Result<EventDetails>> CreateAsync(EventDraft draft, Guid organizerId, CancellationToken cancellationToken);
    Task<EventOwner?> OwnerAsync(Guid eventId, CancellationToken cancellationToken);
    Task<Result<EventDetails>> PublishAsync(Guid eventId, Guid organizerId, CancellationToken cancellationToken);
}
