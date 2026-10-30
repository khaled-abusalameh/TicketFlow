using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Catalog;

public sealed class SqlEventDiscovery(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : IEventDiscovery
{
    public async Task<Result<EventPage>> SearchAsync(string? text, string? cursor, CancellationToken cancellationToken)
    {
        var search = EventSearchSpecification.Parse(text, cursor);
        if (!search.IsSuccess) return Result<EventPage>.Failure(search.Error!);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        const int pageSize = 20;
        var rows = await db.Events.Where(search.Value.Criteria(clock.GetUtcNow())).OrderBy(x => x.StartsAt).ThenBy(x => x.Slug)
            .Select(x => new EventDetails(x.Id.Value, x.Slug, x.Title, x.Venue, x.StartsAt)).Take(pageSize + 1).ToListAsync(cancellationToken);
        var page = rows.Take(pageSize).ToArray();
        return Result<EventPage>.Success(new EventPage(page, rows.Count > pageSize ? EventSearchSpecification.Encode(page[^1]) : null));
    }
}
