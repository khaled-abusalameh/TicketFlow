using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Events;

public enum EventStatus { Draft, Published, Cancelled }

public sealed class Event
{
    private Event() { }

    public EventId Id { get; private set; }
    public CustomerId OrganizerId { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Venue { get; private set; } = string.Empty;
    public DateTimeOffset StartsAt { get; private set; }
    public EventStatus Status { get; private set; }
    public bool IsDeleted { get; private set; }

    public static Result<Event> Schedule(CustomerId organizerId, string slug, string title, string venue,
        DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (organizerId.Value == Guid.Empty || string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160
            || string.IsNullOrWhiteSpace(venue) || venue.Trim().Length > 160)
        {
            return Result<Event>.Failure("event.details", "An organizer, title and venue are required (maximum 160 characters each).");
        }
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 120 || slug.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
        {
            return Result<Event>.Failure("event.slug", "Use a lowercase URL slug containing letters, digits and hyphens.");
        }
        if (startsAt <= now)
        {
            return Result<Event>.Failure("event.past", "An event must start in the future.");
        }
        return Result<Event>.Success(new Event
        {
            Id = EventId.New(),
            OrganizerId = organizerId,
            Slug = slug,
            Title = title.Trim(),
            Venue = venue.Trim(),
            StartsAt = startsAt.ToUniversalTime(),
        });
    }

    public Result<Unit> Publish(int configuredSeatCount, DateTimeOffset now)
    {
        if (Status != EventStatus.Draft || IsDeleted || StartsAt <= now)
        {
            return Result<Unit>.Failure("event.not_publishable", "Only a future draft event can be published.");
        }
        if (configuredSeatCount <= 0)
        {
            return Result<Unit>.Failure("event.no_seats", "Configure at least one priced seat before publishing.");
        }
        Status = EventStatus.Published;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> CancelBeforeStart(DateTimeOffset now)
    {
        if (Status != EventStatus.Published || IsDeleted || StartsAt <= now)
            return Result<Unit>.Failure("event.closed", "Only a published event before its start can be cancelled.");
        Status = EventStatus.Cancelled;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> DeleteDraft()
    {
        if (Status != EventStatus.Draft)
        {
            return Result<Unit>.Failure("event.published", "A published event requires the cancellation workflow.");
        }
        IsDeleted = true;
        return Result<Unit>.Success(Unit.Value);
    }
}
