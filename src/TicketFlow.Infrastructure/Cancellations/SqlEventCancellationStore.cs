using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Cancellations;
using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Persistence;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed class SqlEventCancellationStore(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : IEventCancellationStore
{
    private static Result<EventCancellationView> Missing() => Result<EventCancellationView>.Failure("event.not_found", "Event not found or not assigned to this account.");
    public async Task<IReadOnlyList<ManagedCancellationEvent>> ListAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var shows = await db.Events.AsNoTracking().Where(x => x.Status != EventStatus.Draft).OrderByDescending(x => x.StartsAt).ToListAsync(ct);
        var result = new List<ManagedCancellationEvent>();
        foreach (var show in shows)
            if (await SqlCancellationStore.OperatorAsync(db, actor, show, ct)) result.Add(new(show.Id.Value, show.Title, show.StartsAt, show.Status.ToString()));
        return result.Take(200).ToArray();
    }
    public async Task<Result<EventCancellationView>> GetAsync(Guid actor, Guid eventId, int offset, CancellationToken ct)
    {
        if (offset < 0) return Result<EventCancellationView>.Failure("event.validation", "Offset must be nonnegative.");
        await using var db = await contexts.CreateDbContextAsync(ct);
        var show = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == new EventId(eventId), ct);
        if (show is null || !await SqlCancellationStore.OperatorAsync(db, actor, show, ct)) return Missing();
        return Result<EventCancellationView>.Success(await ViewAsync(db, show, offset, ct));
    }
    private static async Task<bool> AdmittedAsync(TicketFlowDbContext db, EventId id, CancellationToken ct) =>
        await (from a in db.Set<AdmissionRecord>() join o in db.Orders on a.OrderId equals o.Id where o.EventId == id select a.OrderId).AnyAsync(ct)
        || await (from a in db.Set<SeatAdmissionRecord>() join o in db.Orders on a.OrderId equals o.Id where o.EventId == id select a.OrderId).AnyAsync(ct);
    private async Task<EventCancellationView> ViewAsync(TicketFlowDbContext db, Event show, int offset, CancellationToken ct)
    {
        var job = await db.Set<EventCancellationRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.EventId == show.Id, ct);
        var orders = await db.Orders.AsNoTracking().Where(x => x.EventId == show.Id).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var full = await (from r in db.Set<CancellationRecord>().AsNoTracking() join o in db.Orders on r.OrderId equals o.Id where o.EventId == show.Id select r).ToListAsync(ct);
        var seats = await (from r in db.Set<SeatCancellationRecord>().AsNoTracking() join o in db.Orders on r.OrderId equals o.Id where o.EventId == show.Id select r).ToListAsync(ct);
        var items = await db.Set<EventCancellationItem>().AsNoTracking().Where(x => x.EventId == show.Id).ToListAsync(ct);
        var fullByOrder = full.ToDictionary(x => x.OrderId);
        var seatsByOrder = seats.ToLookup(x => x.OrderId);
        var itemsByOrder = items.ToDictionary(x => x.OrderId);
        var rows = orders.Select(o =>
        {
            var whole = fullByOrder.GetValueOrDefault(o.Id);
            var partial = seatsByOrder[o.Id].ToArray();
            var item = itemsByOrder.GetValueOrDefault(o.Id);
            var paid = o.PaidAt is null ? 0 : o.Total.Amount;
            var refunded = whole?.CompletedAt is not null ? whole.RefundAmount : partial.Where(x => x.CompletedAt != null).Sum(x => x.RefundAmount);
            var complete = item?.PreparedAt is not null && (o.PaidAt is null
                ? o.Status is OrderStatus.Cancelled or OrderStatus.Expired
                : whole is not null ? whole.CompletedAt is not null
                : partial.Length == o.SeatCount && partial.All(x => x.CompletedAt is not null));
            var attempts = Math.Max(item?.Attempts ?? 0, Math.Max(whole?.Attempts ?? 0, partial.Select(x => x.Attempts).DefaultIfEmpty().Max()));
            var retrying = !complete && (item?.LastError is not null || (whole is { CompletedAt: null, Attempts: > 1 }) || partial.Any(x => x.CompletedAt is null && x.Attempts > 1));
            var status = job is null ? "Preview" : complete ? "Completed" : retrying ? "Retrying" : item?.PreparedAt is null ? "Queued" : "RefundPending";
            return new EventRefundBooking(o.Id.Value, status, paid, refunded, o.Total.Currency, attempts, retrying ? "Processing will retry automatically." : null);
        }).ToArray();
        var totals = rows.GroupBy(x => x.Currency).Select(g => new EventRefundTotal(g.Key, g.Sum(x => x.PaidAmount), g.Sum(x => x.RefundedAmount), g.Sum(x => x.PaidAmount - x.RefundedAmount))).ToArray();
        var done = rows.Count(x => x.Status == "Completed");
        var blocked = job is not null || show.Status != EventStatus.Published ? "closed" : show.StartsAt <= clock.GetUtcNow() ? "event_started" : await AdmittedAsync(db, show.Id, ct) ? "admitted" : null;
        return new(new EventDetails(show.Id.Value, show.Slug, show.Title, show.Venue, show.StartsAt), job is null ? "Preview" : done == rows.Length ? "Completed" : "Processing", blocked is null, blocked, job?.Reason, job?.RequestedAt,
            rows.Length, done, rows.Length - done, rows.Count(x => x.Status == "Retrying"), totals, rows.Skip(offset).Take(100).ToArray(), offset);
    }
    public async Task<Result<EventCancellationView>> CancelAsync(Guid actor, Guid eventId, Guid key, string reason, CancellationToken ct)
    {
        if (key == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 5 or > 300)
            return Result<EventCancellationView>.Failure("event.validation", "A UUID request key and a reason of 5–300 characters are required.");
        reason = reason.Trim();
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Shared', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            // Lock the request before the event: concurrent reuse across different events is serialized too.
            var resource = "ticketflow:event-cancel:" + actor + ":" + key;
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            await EventLifecycleLock.ExclusiveAsync(db, new EventId(eventId), ct);
            var show = await db.Events.SingleOrDefaultAsync(x => x.Id == new EventId(eventId), ct);
            if (show is null || !await SqlCancellationStore.OperatorAsync(db, actor, show, ct)) return Missing();
            var replay = await db.Set<EventCancellationRecord>().SingleOrDefaultAsync(x => x.ActorId == actor && x.RequestKey == key, ct);
            if (replay is not null && (replay.EventId != show.Id || replay.Reason != reason))
                return Result<EventCancellationView>.Failure("event.conflict", "This request key belongs to another cancellation intent.");
            if (await db.Set<EventCancellationRecord>().AnyAsync(x => x.EventId == show.Id, ct))
                return Result<EventCancellationView>.Success(await ViewAsync(db, show, 0, ct));
            if (await AdmittedAsync(db, show.Id, ct)) return Result<EventCancellationView>.Failure("event.admitted", "An event with admissions cannot be cancelled.");
            var now = clock.GetUtcNow(); var transition = show.CancelBeforeStart(now);
            if (!transition.IsSuccess) return Result<EventCancellationView>.Failure(transition.Error!);
            db.Add(new EventCancellationRecord { EventId = show.Id, ActorId = actor, RequestKey = key, Reason = reason, RequestedAt = now });
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.EventCancellationItems (EventId,OrderId,RetryAt,Attempts) SELECT EventId,Id,{now},0 FROM dbo.Orders WHERE EventId={eventId}", ct);
            await tx.CommitAsync(ct);
            return Result<EventCancellationView>.Success(await ViewAsync(db, show, 0, ct));
        }
        catch (SqlException e) when (e.Number is 1205 or 1222 or 51003)
        { return Result<EventCancellationView>.Failure("cancellation.busy", "Cancellation is busy. Retry the same request key."); }
    }
}
