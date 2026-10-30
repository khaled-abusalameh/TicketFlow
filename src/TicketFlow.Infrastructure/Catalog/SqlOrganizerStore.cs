using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Messaging;
using TicketFlow.Application.Organizing;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Catalog;

public sealed class SqlOrganizerStore(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : IOrganizerStore
{
    public async Task<Result<EventDetails>> CreateAsync(EventDraft draft, Guid organizerId, CancellationToken cancellationToken)
    {
        if (draft.Seats is null || draft.Seats.Count is < 1 or > 2000) return Result<EventDetails>.Failure("event.validation", "Configure between 1 and 2,000 seats.");
        var created = Event.Schedule(new CustomerId(organizerId), draft.Slug, draft.Title, draft.Venue, draft.StartsAt, clock.GetUtcNow());
        if (!created.IsSuccess) return Result<EventDetails>.Failure(created.Error!);
        var show = created.Value;
        var seats = new List<Seat>();
        foreach (var input in draft.Seats)
        {
            if (input is null) return Result<EventDetails>.Failure("event.validation", "Every seat needs a label, tier and price.");
            var price = Money.Create(input.Amount, input.Currency);
            if (!price.IsSuccess) return Result<EventDetails>.Failure(price.Error!);
            var seat = Seat.Create(show.Id, input.Label, input.Tier, price.Value);
            if (!seat.IsSuccess) return Result<EventDetails>.Failure(seat.Error!);
            seats.Add(seat.Value);
        }
        if (seats.Select(x => x.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count() != seats.Count)
            return Result<EventDetails>.Failure("event.validation", "Seat labels must be unique within the event.");
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.Events.Add(show);
        db.Seats.AddRange(seats);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        { return Result<EventDetails>.Failure("event.slug_taken", "Choose another event URL slug."); }
        return Result<EventDetails>.Success(Details(show));
    }

    public async Task<EventOwner?> OwnerAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Events.Where(x => x.Id == new EventId(eventId)).Select(x => new EventOwner(x.Id.Value, x.OrganizerId.Value)).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Result<EventDetails>> PublishAsync(Guid eventId, Guid organizerId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var show = await db.Events.SingleOrDefaultAsync(x => x.Id == new EventId(eventId) && x.OrganizerId == new CustomerId(organizerId), cancellationToken);
        if (show is null) return Result<EventDetails>.Failure("event.not_found", "The event was not found.");
        var seats = await db.Seats.Where(x => x.EventId == show.Id).Select(x => x.Id).ToListAsync(cancellationToken);
        var published = show.Publish(seats.Count, clock.GetUtcNow());
        if (!published.IsSuccess) return Result<EventDetails>.Failure(published.Error!);
        // Publication invalidates negative details/seat cache entries through the existing durable seat-event route.
        db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(show.Id.Value, seats[0].Value), clock.GetUtcNow()));
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Result<EventDetails>.Failure("event.conflict", "The event changed. Reload it before publishing."); }
        return Result<EventDetails>.Success(Details(show));
    }

    private static EventDetails Details(Event show) => new(show.Id.Value, show.Slug, show.Title, show.Venue, show.StartsAt);
}
