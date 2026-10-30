using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;

namespace TicketFlow.Application.Catalog;

public sealed record EventPage(IReadOnlyList<EventDetails> Items, string? NextCursor);
public sealed record EventCursor(DateTimeOffset StartsAt, string Slug);

public interface IEventDiscovery
{
    Task<Result<EventPage>> SearchAsync(string? text, string? cursor, CancellationToken cancellationToken);
}

// Specification centralizes the public visibility/search/keyset predicate; translating it remains the SQL adapter's responsibility.
public sealed record EventSearchSpecification(string? Text, EventCursor? After)
{
    public Expression<Func<Event, bool>> Criteria(DateTimeOffset now) => show =>
        show.Status == EventStatus.Published && show.StartsAt > now
        && (Text == null || show.Title.Contains(Text) || show.Venue.Contains(Text))
        && (After == null || show.StartsAt > After.StartsAt || show.StartsAt == After.StartsAt && show.Slug.CompareTo(After.Slug) > 0);

    public static Result<EventSearchSpecification> Parse(string? text, string? cursor)
    {
        if (text?.Length > 100 || cursor?.Length > 512) return Invalid();
        EventCursor? after = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            try
            {
                after = JsonSerializer.Deserialize<EventCursor>(Convert.FromBase64String(cursor));
                if (after is null || after.StartsAt == default || string.IsNullOrEmpty(after.Slug) || after.Slug.Length > 120) return Invalid();
            }
            catch (Exception error) when (error is FormatException or JsonException) { return Invalid(); }
        }
        return Result<EventSearchSpecification>.Success(new(string.IsNullOrWhiteSpace(text) ? null : text.Trim(), after));
    }

    public static string Encode(EventDetails last) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new EventCursor(last.StartsAt, last.Slug))));
    private static Result<EventSearchSpecification> Invalid() => Result<EventSearchSpecification>.Failure("search.validation", "Use a search up to 100 characters and a cursor returned by this API.");
}
