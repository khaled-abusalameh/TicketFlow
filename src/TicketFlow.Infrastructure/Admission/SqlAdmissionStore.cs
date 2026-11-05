using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Admission;
using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;

namespace TicketFlow.Infrastructure.Admission;

public sealed class SqlAdmissionStore(IDbContextFactory<TicketFlowDbContext> contexts, JwtSettings settings, TimeProvider clock) : IAdmissionStore
{
    private static Result<T> Denied<T>() => Result<T>.Failure("gate.forbidden", "No admission permission for this event.");
    private static Result<T> Missing<T>() => Result<T>.Failure("ticket.not_found", "No ready paid ticket matches this event and QR.");
    private static async Task<IQueryable<Event>> AllowedAsync(TicketFlowDbContext db, Guid actor, CancellationToken ct)
    {
        var user = await db.Set<UserRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor, ct);
        var published = db.Events.Where(e => e.Status == EventStatus.Published);
        if (user?.IsAdministrator == true) return published;
        if (user?.Role != "Inspector") return published.Where(e => false);
        var ids = await (from booking in db.Set<HallBooking>()
                         join hall in db.Set<HallRecord>() on booking.HallId equals hall.Id
                         join venue in db.Set<VenueRecord>() on hall.VenueId equals venue.Id
                         join member in db.Set<VenueMembership>() on venue.Id equals member.VenueId
                         where venue.Active && member.UserId == actor && member.Permission == "Inspector"
                         select booking.EventId).ToListAsync(ct);
        var eventIds = ids.Select(id => new EventId(id)).ToArray();
        return published.Where(e => eventIds.Contains(e.Id));
    }
    private static EventDetails View(Event e) => new(e.Id.Value, e.Slug, e.Title, e.Venue, e.StartsAt);
    public async Task<Result<IReadOnlyList<EventDetails>>> EventsAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await db.Set<UserRecord>().AnyAsync(x => x.Id == actor && (x.IsAdministrator || x.Role == "Inspector"), ct)) return Denied<IReadOnlyList<EventDetails>>();
        var events = await (await AllowedAsync(db, actor, ct)).OrderByDescending(x => x.StartsAt).Take(200).ToListAsync(ct);
        return Result<IReadOnlyList<EventDetails>>.Success(events.Select(View).ToArray());
    }
    public Task<Result<GateTicket>> InspectAsync(Guid actor, GateRequest request, CancellationToken ct) => CheckAsync(actor, request, null, ct);
    public Task<Result<GateTicket>> AdmitAsync(Guid actor, GateRequest request, Guid key, CancellationToken ct)
        => key == Guid.Empty ? Task.FromResult(Result<GateTicket>.Failure("gate.validation", "A non-zero UUID Idempotency-Key is required.")) : CheckAsync(actor, request, key, ct);
    private async Task<Result<GateTicket>> CheckAsync(Guid actor, GateRequest request, Guid? key, CancellationToken ct)
    {
        if (request.EventId == Guid.Empty || !TicketCode.TryOrder(request.Code, out var orderId)) return Missing<GateTicket>();
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Shared with management writes so revocation cannot race a successful admission.
            // Shared readers allow independent gates; only permission mutations take Exclusive.
            await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Shared', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Gate busy', 1;", ct);
            var show = await (await AllowedAsync(db, actor, ct)).SingleOrDefaultAsync(x => x.Id == new EventId(request.EventId), ct);
            if (show is null) return Denied<GateTicket>();
            if (key is not null)
            {
                var resource = "ticketflow:admit:" + actor + ":" + key;
                await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Gate busy', 1;", ct);
                if (await db.Set<AdmissionRecord>().AnyAsync(x => x.ActorId == actor && x.RequestKey == key && x.OrderId != new OrderId(orderId), ct))
                    return Result<GateTicket>.Failure("gate.conflict", "This request key belongs to another admission.");
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Orders WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id={orderId}", ct);
            }
            var order = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == new OrderId(orderId) && x.EventId == show.Id && x.Status == OrderStatus.Paid, ct);
            if (order is null || !TicketCode.Valid(settings, request.Code, orderId, order.CustomerId.Value)
                || !await db.Set<TicketDocument>().AnyAsync(x => x.OrderId == orderId && x.CustomerId == order.CustomerId.Value, ct)) return Missing<GateTicket>();
            var admission = await db.Set<AdmissionRecord>().SingleOrDefaultAsync(x => x.OrderId == new OrderId(orderId), ct);
            var status = admission is null ? "Ready" : "AlreadyUsed";
            if (key is not null && admission is null)
            {
                admission = new() { OrderId = new OrderId(orderId), ActorId = actor, RequestKey = key.Value, AdmittedAt = clock.GetUtcNow() };
                db.Add(admission);
                await db.SaveChangesAsync(ct);
                status = "Admitted";
            }
            else if (key is not null && admission?.ActorId == actor && admission.RequestKey == key) status = "Replay";
            var name = admission is null ? null : await db.Set<UserRecord>().Where(x => x.Id == admission.ActorId).Select(x => x.DisplayName).SingleAsync(ct);
            await tx.CommitAsync(ct);
            return Result<GateTicket>.Success(new(orderId, View(show), order.Seats.OrderBy(x => x.Label).Select(x => x.Label).ToArray(), status, admission?.AdmittedAt, name));
        }
        catch (SqlException e) when (e.Number is 1205 or 1222 or 51003)
        { return Result<GateTicket>.Failure("gate.busy", "Admission could not be confirmed. Retry with the same request key."); }
    }
    public async Task<Result<IReadOnlyList<AdmissionEntry>>> HistoryAsync(Guid actor, Guid eventId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await (await AllowedAsync(db, actor, ct)).AnyAsync(x => x.Id == new EventId(eventId), ct)) return Denied<IReadOnlyList<AdmissionEntry>>();
        var rows = await (from admission in db.Set<AdmissionRecord>()
                          join order in db.Orders.AsNoTracking().Include(x => x.Seats) on admission.OrderId equals order.Id
                          join user in db.Set<UserRecord>() on admission.ActorId equals user.Id
                          where order.EventId == new EventId(eventId)
                          orderby admission.AdmittedAt descending, admission.OrderId
                          select new { admission, order, user.DisplayName }).Take(100).ToListAsync(ct);
        return Result<IReadOnlyList<AdmissionEntry>>.Success(rows.Select(x => new AdmissionEntry(x.admission.OrderId.Value, x.order.Seats.OrderBy(s => s.Label).Select(s => s.Label).ToArray(), x.admission.AdmittedAt, x.DisplayName)).ToArray());
    }
}
