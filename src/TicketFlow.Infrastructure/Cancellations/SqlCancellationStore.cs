using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Cancellations;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed partial class SqlCancellationStore(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : ICancellationStore
{
    private static Result<BookingManagement> Missing() => Result<BookingManagement>.Failure("order.not_found", "Booking not found or not assigned to this account.");
    internal static async Task<bool> OperatorAsync(TicketFlowDbContext db, Guid actor, Event show, CancellationToken ct)
    {
        var user = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        if (user?.IsAdministrator == true) return true;
        if (user is null) return false;
        var venue = await (from booking in db.Set<HallBooking>()
                           join hall in db.Set<HallRecord>() on booking.HallId equals hall.Id
                           where booking.EventId == show.Id.Value
                           select (Guid?)hall.VenueId).SingleOrDefaultAsync(ct);
        if (venue is null) return user.Role == "Organizer" && show.OrganizerId == new CustomerId(actor);
        if (!await db.Set<VenueRecord>().AnyAsync(v => v.Id == venue && v.Active, ct)) return false;
        return await db.Set<VenueMembership>().AnyAsync(m => m.UserId == actor && m.VenueId == venue &&
            ((user.CanManageVenues && m.Permission == "Manager") || (user.Role == "Organizer" && show.OrganizerId == new CustomerId(actor) && m.Permission == "Organizer")), ct);
    }
    private async Task<BookingManagement> ViewAsync(TicketFlowDbContext db, Order order, Event show, Guid actor, bool operational, CancellationToken ct)
    {
        var cancellation = await db.Set<CancellationRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == order.Id, ct);
        var admitted = (await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct) || await db.Set<SeatAdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct));
        var partial = await db.Set<SeatCancellationRecord>().AsNoTracking().Where(x => x.OrderId == order.Id).ToListAsync(ct);
        var entries = await db.Set<SeatAdmissionRecord>().Where(x => x.OrderId == order.Id).Select(x => x.SeatId).ToListAsync(ct);
        var oldAdmission = await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct);
        var statuses = order.Seats.Select(line =>
        {
            var refund = partial.SingleOrDefault(x => x.SeatId == line.SeatId);
            var entered = oldAdmission || entries.Contains(line.SeatId);
            var blocked = show.Status == EventStatus.Cancelled ? "event_cancelled" : entered ? "admitted" : refund is not null || cancellation is not null || order.Status != OrderStatus.Paid ? "closed" : !operational && show.StartsAt <= clock.GetUtcNow() ? "event_started" : null;
            return new SeatCancellationStatus(line.SeatId.Value, refund is not null ? refund.CompletedAt is null ? "RefundPending" : "Refunded" : entered ? "Admitted" : order.Status.ToString(), blocked is null, blocked, refund is null ? null : SeatView(refund));
        }).ToArray();
        var reason = show.Status == EventStatus.Cancelled ? "event_cancelled" : partial.Count > 0 ? "partial_cancellation" : admitted ? "admitted" : order.Status is not (OrderStatus.Pending or OrderStatus.Paid) ? "closed" : !operational && show.StartsAt <= clock.GetUtcNow() ? "event_started" : null;
        return new(order.Id.Value, new EventDetails(show.Id.Value, show.Slug, show.Title, show.Venue, show.StartsAt),
            order.Seats.OrderBy(x => x.Label).Select(x => new BookedSeat(x.SeatId.Value, x.Label, x.Tier, x.Price.Amount, x.Price.Currency)).ToArray(),
            partial.Count == order.SeatCount && partial.All(x => x.CompletedAt != null) ? "Cancelled" : order.Status.ToString(), order.Total.Amount, order.Total.Currency, reason is null, reason,
            cancellation is null ? null : new(cancellation.CompletedAt is null ? "RefundPending" : cancellation.PaymentReference is null ? "Cancelled" : "Refunded",
                cancellation.RefundAmount, cancellation.Currency, cancellation.Reason, cancellation.RequestedAt, cancellation.CompletedAt, cancellation.RefundReference))
        { EventCancelled = show.Status == EventStatus.Cancelled, SeatStatuses = statuses, RefundedAmount = partial.Where(x => x.CompletedAt != null).Sum(x => x.RefundAmount), RefundPendingAmount = partial.Where(x => x.CompletedAt == null).Sum(x => x.RefundAmount) };
    }
    public async Task<IReadOnlyList<BookingManagement>> MineAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var rows = await (from order in db.Orders.AsNoTracking().Include(x => x.Seats)
                          join show in db.Events on order.EventId equals show.Id
                          where order.CustomerId == new CustomerId(actor)
                          orderby order.CreatedAt descending
                          select new { order, show }).Take(100).ToListAsync(ct);
        var views = new List<BookingManagement>();
        foreach (var row in rows) views.Add(await ViewAsync(db, row.order, row.show, actor, await OperatorAsync(db, actor, row.show, ct), ct));
        return views;
    }
    public async Task<Result<BookingManagement>> GetAsync(Guid actor, Guid orderId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var order = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == new OrderId(orderId), ct);
        if (order is null) return Missing();
        var show = await db.Events.SingleAsync(x => x.Id == order.EventId, ct);
        var operational = await OperatorAsync(db, actor, show, ct);
        if (order.CustomerId != new CustomerId(actor) && !operational) return Missing();
        return Result<BookingManagement>.Success(await ViewAsync(db, order, show, actor, operational, ct));
    }
    public async Task<Result<BookingManagement>> RequestAsync(Guid actor, Guid orderId, Guid key, string reason, CancellationToken ct)
    {
        if (key == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 5 or > 300)
            return Result<BookingManagement>.Failure("cancellation.validation", "A UUID request key and a reason of 5–300 characters are required.");
        reason = reason.Trim();
        await using var db = await contexts.CreateDbContextAsync(ct);
        var identity = await db.Orders.AsNoTracking().Include(x => x.Seats).SingleOrDefaultAsync(x => x.Id == new OrderId(orderId), ct);
        if (identity is null) return Missing();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Shared', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            await EventLifecycleLock.SharedAsync(db, identity.EventId, ct);
            var resource = "ticketflow:cancel:" + actor + ":" + key;
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Cancellation busy', 1;", ct);
            await LockAsync(db, identity, ct);
            var order = await db.Orders.Include(x => x.Seats).SingleAsync(x => x.Id == identity.Id, ct);
            var show = await db.Events.SingleAsync(x => x.Id == order.EventId, ct);
            var operational = await OperatorAsync(db, actor, show, ct);
            if (show.Status == EventStatus.Cancelled) return Result<BookingManagement>.Failure("cancellation.closed", "Event cancellation is already processing the remaining refunds.");
            if (order.CustomerId != new CustomerId(actor) && !operational) return Missing();
            if (await db.Set<SeatCancellationRecord>().AnyAsync(x => x.ActorId == actor && x.RequestKey == key, ct))
                return Result<BookingManagement>.Failure("cancellation.conflict", "This key belongs to a seat cancellation.");
            var replay = await db.Set<CancellationRecord>().SingleOrDefaultAsync(x => x.ActorId == actor && x.RequestKey == key, ct);
            if (replay is not null && (replay.OrderId != order.Id || replay.Reason != reason))
                return Result<BookingManagement>.Failure("cancellation.conflict", "This request key belongs to a different cancellation intent.");
            var existing = await db.Set<CancellationRecord>().SingleOrDefaultAsync(x => x.OrderId == order.Id, ct);
            if (existing is not null) return Result<BookingManagement>.Success(await ViewAsync(db, order, show, actor, operational, ct));
            if (await db.Set<SeatCancellationRecord>().AnyAsync(x => x.OrderId == order.Id, ct))
                return Result<BookingManagement>.Failure("cancellation.conflict", "Cancel the remaining eligible seats individually after a partial cancellation.");
            if ((await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct) || await db.Set<SeatAdmissionRecord>().AnyAsync(x => x.OrderId == order.Id, ct)))
                return Result<BookingManagement>.Failure("cancellation.admitted", "An admitted ticket cannot be cancelled or refunded.");
            if (!operational && show.StartsAt <= clock.GetUtcNow())
                return Result<BookingManagement>.Failure("cancellation.forbidden", "Customer cancellation closes when the event starts. Contact an authorized operator.");
            if (order.Status is not (OrderStatus.Pending or OrderStatus.Paid))
                return Result<BookingManagement>.Failure("cancellation.closed", "This booking is no longer cancellable.");
            var paid = order.Status == OrderStatus.Paid; var now = clock.GetUtcNow();
            var record = new CancellationRecord
            {
                OrderId = order.Id,
                ActorId = actor,
                RequestKey = key,
                Reason = reason,
                RefundAmount = paid ? order.Total.Amount : 0,
                Currency = order.Total.Currency,
                PaymentReference = paid ? order.PaymentReference : null,
                RequestedAt = now,
                RetryAt = now,
                CompletedAt = paid ? null : now
            };
            if (paid) { var transition = order.RequestRefund(); if (!transition.IsSuccess) return Result<BookingManagement>.Failure(transition.Error!); }
            else
            {
                order.Cancel();
                foreach (var line in order.Seats)
                {
                    var seat = await db.Seats.SingleAsync(x => x.Id == line.SeatId, ct);
                    var hold = await db.Holds.SingleAsync(x => x.Id == line.HoldId, ct);
                    if (seat.ActiveHoldId == hold.Id) seat.Release(hold.Id);
                    if (hold.Status == HoldStatus.Active) hold.Release(hold.CustomerId);
                    db.Add(OutboxMessage.Create(EventKinds.SeatChanged, new SeatChangedV1(order.EventId.Value, seat.Id.Value), now));
                }
            }
            db.Add(record); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Result<BookingManagement>.Success(await ViewAsync(db, order, show, actor, operational, ct));
        }
        catch (SqlException e) when (e.Number is 1205 or 1222 or 51003)
        { return Result<BookingManagement>.Failure("cancellation.busy", "Cancellation is busy. Retry the same request key."); }
    }
    internal static async Task LockAsync(TicketFlowDbContext db, Order order, CancellationToken ct)
    {
        foreach (var line in order.Seats.OrderBy(x => x.SeatId.Value))
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Seats WITH (UPDLOCK,HOLDLOCK,ROWLOCK) WHERE Id={line.SeatId.Value}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Orders WITH (UPDLOCK,HOLDLOCK,ROWLOCK) WHERE Id={order.Id.Value}", ct);
    }
}
