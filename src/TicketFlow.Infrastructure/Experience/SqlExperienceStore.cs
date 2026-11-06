using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Experience;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Cancellations;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Infrastructure.Experience;

public sealed class SqlExperienceStore(IDbContextFactory<TicketFlowDbContext> contexts, JwtSettings settings, TimeProvider clock) : IExperienceStore
{
    public async Task<OrderDetails?> OrderAsync(Guid orderId, Guid customerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var row = await (from order in db.Orders.AsNoTracking().Include(x => x.Seats)
                         join show in db.Events on order.EventId equals show.Id
                         join seat in db.Seats on order.SeatId equals seat.Id
                         where order.Id == new OrderId(orderId) && order.CustomerId == new CustomerId(customerId)
                         select new { Order = order, Event = show, Seat = seat }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var item = row.Order;
        return new OrderDetails(new BookingReceipt(item.Id.Value, item.HoldId.Value, item.SeatId.Value, item.ExpiresAt, item.Total.Amount, item.Total.Currency, item.Status.ToString()) { Seats = Lines(item) },
            new EventDetails(row.Event.Id.Value, row.Event.Slug, row.Event.Title, row.Event.Venue, row.Event.StartsAt), Labels(item), Tiers(item));
    }

    public async Task<IReadOnlyList<TicketView>> TicketsAsync(Guid customerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var rows = await (from order in db.Orders.AsNoTracking().Include(x => x.Seats)
                          join show in db.Events on order.EventId equals show.Id
                          join seat in db.Seats on order.SeatId equals seat.Id
                          where order.CustomerId == new CustomerId(customerId) && order.Status == OrderStatus.Paid && show.Status == EventStatus.Published
                          orderby order.PaidAt descending, order.Id
                          select new { Order = order, Event = show, Seat = seat }).Take(100).ToListAsync(ct);
        var ids = rows.Select(x => x.Order.Id.Value).ToArray();
        var ready = (await db.Set<TicketDocument>().Where(x => x.CustomerId == customerId && ids.Contains(x.OrderId)).Select(x => x.OrderId).ToListAsync(ct)).ToHashSet();
        var typedIds = ids.Select(id => new OrderId(id)).ToArray();
        var admitted = await db.Set<SeatAdmissionRecord>().AsNoTracking().Where(a => typedIds.Contains(a.OrderId)).ToListAsync(ct);
        var legacy = await db.Set<AdmissionRecord>().AsNoTracking().Where(a => typedIds.Contains(a.OrderId)).ToListAsync(ct);
        var cancelled = await db.Set<SeatCancellationRecord>().AsNoTracking().Where(x => typedIds.Contains(x.OrderId)).ToListAsync(ct);
        return rows.Select(x => BuildTicket(x.Order, new EventDetails(x.Event.Id.Value, x.Event.Slug, x.Event.Title, x.Event.Venue, x.Event.StartsAt),
            ready.Contains(x.Order.Id.Value), admitted, legacy, cancelled)).Where(x => x.SeatTickets.Count > 0).ToArray();
    }

    public async Task<TicketView?> ReadyTicketAsync(Guid orderId, Guid customerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var order = await db.Orders.AsNoTracking().Include(o => o.Seats).SingleOrDefaultAsync(o => o.Id == new OrderId(orderId) && o.CustomerId == new CustomerId(customerId) && o.Status == OrderStatus.Paid, ct);
        if (order is null || !await db.Set<TicketDocument>().AnyAsync(t => t.OrderId == orderId && t.CustomerId == customerId, ct)) return null;
        var show = await db.Events.SingleAsync(e => e.Id == order.EventId, ct);
        if (show.Status != EventStatus.Published) return null;
        var cancelled = await db.Set<SeatCancellationRecord>().AsNoTracking().Where(x => x.OrderId == order.Id).ToListAsync(ct);
        if (cancelled.Count == order.SeatCount) return null;
        return BuildTicket(order, new(show.Id.Value, show.Slug, show.Title, show.Venue, show.StartsAt), true,
            await db.Set<SeatAdmissionRecord>().AsNoTracking().Where(a => a.OrderId == order.Id).ToListAsync(ct),
            await db.Set<AdmissionRecord>().AsNoTracking().Where(a => a.OrderId == order.Id).ToListAsync(ct), cancelled);
    }
    private TicketView BuildTicket(Order order, EventDetails show, bool ready, IReadOnlyList<SeatAdmissionRecord> admissions, IReadOnlyList<AdmissionRecord> legacy, IReadOnlyList<SeatCancellationRecord> cancelled)
    {
        var old = legacy.SingleOrDefault(a => a.OrderId == order.Id);
        var active = order.Seats.Where(s => !cancelled.Any(c => c.OrderId == order.Id && c.SeatId == s.SeatId)).ToArray();
        var tickets = active.OrderBy(s => s.Label).Select(s => new SeatTicket(s.SeatId.Value, s.Label, s.Tier, s.Price.Amount, s.Price.Currency, ready,
            ready ? TicketCode.CreateSeat(settings, order.Id.Value, order.CustomerId.Value, s.SeatId.Value) : null,
            old?.AdmittedAt ?? admissions.SingleOrDefault(a => a.OrderId == order.Id && a.SeatId == s.SeatId)?.AdmittedAt)).ToArray();
        return new(order.Id.Value, show, string.Join(", ", active.Select(x => x.Label)), string.Join(", ", active.Select(x => x.Tier).Distinct()), active.Sum(x => x.Price.Amount), order.Total.Currency, ready, tickets.Length == 1 ? tickets[0].QrPayload : null)
        { Seats = active.Select(x => new BookedSeat(x.SeatId.Value, x.Label, x.Tier, x.Price.Amount, x.Price.Currency)).ToArray(), SeatTickets = tickets };
    }

    public async Task<IReadOnlyList<NotificationView>> NotificationsAsync(Guid customerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var notes = await db.Set<CustomerNotification>().Where(x => x.CustomerId == customerId)
            .OrderByDescending(x => x.CreatedAt).Select(x => new NotificationView(x.OrderId, x.Message, x.CreatedAt)).Take(50).ToListAsync(ct);
        var cancellations = await (from cancellation in db.Set<CancellationRecord>()
                                   join order in db.Orders on cancellation.OrderId equals order.Id
                                   where order.CustomerId == new CustomerId(customerId)
                                   orderby cancellation.RequestedAt descending
                                   select cancellation).Take(50).ToListAsync(ct);
        var noteIds = notes.Select(n => new OrderId(n.OrderId)).ToArray();
        var cancelledNoteIds = (await db.Set<CancellationRecord>().Where(c => noteIds.Contains(c.OrderId)).Select(c => c.OrderId).ToListAsync(ct)).ToHashSet();
        notes.RemoveAll(n => cancelledNoteIds.Contains(new OrderId(n.OrderId)));
        notes.AddRange(cancellations.Select(c => new NotificationView(c.OrderId.Value,
            c.CompletedAt is null ? "Cancellation accepted. Simulated refund pending; admission is disabled." : c.PaymentReference is null ? "Booking cancelled. No payment was taken." : "Booking cancelled. Simulated refund confirmed and seats released.", c.CompletedAt ?? c.RequestedAt)));
        return notes.OrderByDescending(n => n.CreatedAt).Take(50).ToArray();
    }

    public async Task<Dashboard> DashboardAsync(Guid organizerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var owner = new CustomerId(organizerId);
        var events = await db.Events.AsNoTracking().Where(x => x.OrganizerId == owner).OrderByDescending(x => x.StartsAt).Take(100).ToListAsync(ct);
        var tiers = await (from seat in db.Seats
                           join show in db.Events on seat.EventId equals show.Id
                           where show.OrganizerId == owner
                           group seat by new { seat.EventId, seat.Tier, seat.Price.Currency } into tier
                           select new { tier.Key.EventId, tier.Key.Tier, tier.Key.Currency, Capacity = tier.Count(), Sold = tier.Count(x => x.SoldOrderId != null) }).ToListAsync(ct);
        var paid = from order in db.Orders
                   join show in db.Events on order.EventId equals show.Id
                   where show.OrganizerId == owner && (order.Status == OrderStatus.Paid || order.Status == OrderStatus.RefundPending)
                   select order;
        var retained = from order in paid
                       join line in db.Set<OrderSeat>() on order.Id equals line.OrderId
                       where !db.Set<SeatCancellationRecord>().Any(c => c.OrderId == line.OrderId && c.SeatId == line.SeatId && c.CompletedAt != null)
                       select new { order.PaidAt, Amount = line.Price.Amount, Currency = line.Price.Currency };
        var revenue = await retained.GroupBy(x => x.Currency).Select(x => new RevenueTotal(x.Key, x.Sum(o => o.Amount), x.Count())).ToListAsync(ct);
        var since = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date.AddDays(-29), TimeSpan.Zero);
        var sales = await retained.Where(x => x.PaidAt >= since).GroupBy(x => new { Day = x.PaidAt!.Value.Date, x.Currency })
            .OrderBy(x => x.Key.Day)
            .Select(x => new SalesDay(x.Key.Day, x.Key.Currency, x.Sum(o => o.Amount), x.Count())).ToListAsync(ct);
        return new Dashboard(events.Select(x => new OrganizerEvent(new EventDetails(x.Id.Value, x.Slug, x.Title, x.Venue, x.StartsAt), x.Status.ToString())).ToArray(),
            tiers.Select(x => new TierSales(x.EventId.Value, x.Tier, x.Currency, x.Capacity, x.Sold)).ToArray(), revenue, sales);
    }

    public async Task<TicketView?> ValidateTicketAsync(string code, Guid organizerId, CancellationToken ct)
    {
        if (!TicketCode.TrySeat(code, out var id, out var requestedSeat)) return null;
        await using var db = await contexts.CreateDbContextAsync(ct);
        var row = await (from order in db.Orders.AsNoTracking().Include(o => o.Seats)
                         join show in db.Events on order.EventId equals show.Id
                         where order.Id == new OrderId(id) && order.Status == OrderStatus.Paid && show.Status == EventStatus.Published && show.OrganizerId == new CustomerId(organizerId)
                         select new { order, show }).SingleOrDefaultAsync(ct);
        if (row is null || !await db.Set<TicketDocument>().AnyAsync(t => t.OrderId == id, ct)) return null;
        if (requestedSeat is null && (row.order.SeatCount != 1 || !TicketCode.Valid(settings, code, id, row.order.CustomerId.Value))) return null;
        var line = row.order.Seats.SingleOrDefault(s => requestedSeat is null || s.SeatId == new SeatId(requestedSeat.Value));
        if (line is null || (requestedSeat is not null && !TicketCode.ValidSeat(settings, code, id, row.order.CustomerId.Value, line.SeatId.Value))) return null;
        if (await db.Set<SeatCancellationRecord>().AnyAsync(x => x.OrderId == row.order.Id && x.SeatId == line.SeatId, ct)) return null;
        return new(id, new(row.show.Id.Value, row.show.Slug, row.show.Title, row.show.Venue, row.show.StartsAt), line.Label, line.Tier, line.Price.Amount, line.Price.Currency, true, null)
        { Seats = [new(line.SeatId.Value, line.Label, line.Tier, line.Price.Amount, line.Price.Currency)] };
    }

    private static IReadOnlyList<BookedSeat> Lines(Order order) => order.Seats.OrderBy(x => x.Label)
        .Select(x => new BookedSeat(x.SeatId.Value, x.Label, x.Tier, x.Price.Amount, x.Price.Currency)).ToArray();
    private static string Labels(Order order) => string.Join(", ", order.Seats.OrderBy(x => x.Label).Select(x => x.Label));
    private static string Tiers(Order order) => string.Join(", ", order.Seats.Select(x => x.Tier).Distinct().Order());

}
