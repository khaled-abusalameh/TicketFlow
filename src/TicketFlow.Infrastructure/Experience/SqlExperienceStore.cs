using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Experience;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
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
                          where order.CustomerId == new CustomerId(customerId) && order.Status == OrderStatus.Paid
                          orderby order.PaidAt descending, order.Id
                          select new { Order = order, Event = show, Seat = seat }).Take(100).ToListAsync(ct);
        var ids = rows.Select(x => x.Order.Id.Value).ToArray();
        var ready = (await db.Set<TicketDocument>().Where(x => x.CustomerId == customerId && ids.Contains(x.OrderId)).Select(x => x.OrderId).ToListAsync(ct)).ToHashSet();
        return rows.Select(x => new TicketView(x.Order.Id.Value, new EventDetails(x.Event.Id.Value, x.Event.Slug, x.Event.Title, x.Event.Venue, x.Event.StartsAt),
            Labels(x.Order), Tiers(x.Order), x.Order.Total.Amount, x.Order.Total.Currency, ready.Contains(x.Order.Id.Value),
            ready.Contains(x.Order.Id.Value) ? Code(x.Order.Id.Value, customerId) : null)
        { Seats = Lines(x.Order) }).ToArray();
    }

    public async Task<TicketView?> ReadyTicketAsync(Guid orderId, Guid customerId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await db.Orders.AnyAsync(x => x.Id == new OrderId(orderId) && x.CustomerId == new CustomerId(customerId) && x.Status == OrderStatus.Paid, ct)
            || !await db.Set<TicketDocument>().AnyAsync(x => x.OrderId == orderId && x.CustomerId == customerId, ct)) return null;
        var detail = await OrderAsync(orderId, customerId, ct);
        return detail is null ? null : new TicketView(orderId, detail.Event, detail.SeatLabel, detail.Tier,
            detail.Order.Amount, detail.Order.Currency, true, Code(orderId, customerId))
        { Seats = detail.Order.Seats };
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
        var revenue = await paid.GroupBy(x => x.Total.Currency).Select(x => new RevenueTotal(x.Key, x.Sum(o => o.Total.Amount), x.Sum(o => o.SeatCount))).ToListAsync(ct);
        var since = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date.AddDays(-29), TimeSpan.Zero);
        var sales = await paid.Where(x => x.PaidAt >= since).GroupBy(x => new { Day = x.PaidAt!.Value.Date, x.Total.Currency })
            .OrderBy(x => x.Key.Day)
            .Select(x => new SalesDay(x.Key.Day, x.Key.Currency, x.Sum(o => o.Total.Amount), x.Sum(o => o.SeatCount))).ToListAsync(ct);
        return new Dashboard(events.Select(x => new OrganizerEvent(new EventDetails(x.Id.Value, x.Slug, x.Title, x.Venue, x.StartsAt), x.Status.ToString())).ToArray(),
            tiers.Select(x => new TierSales(x.EventId.Value, x.Tier, x.Currency, x.Capacity, x.Sold)).ToArray(), revenue, sales);
    }

    public async Task<TicketView?> ValidateTicketAsync(string code, Guid organizerId, CancellationToken ct)
    {
        if (code.Length > 200) return null;
        var pieces = code.Split('.');
        if (pieces.Length != 3 || pieces[0] != "TF1" || !Guid.TryParseExact(pieces[1], "N", out var id)) return null;
        await using var db = await contexts.CreateDbContextAsync(ct);
        var customer = await (from order in db.Orders
                              join show in db.Events on order.EventId equals show.Id
                              where order.Id == new OrderId(id) && order.Status == OrderStatus.Paid && show.OrganizerId == new CustomerId(organizerId)
                              select new { order.CustomerId }).SingleOrDefaultAsync(ct);
        if (customer is null) return null;
        var expected = Encoding.UTF8.GetBytes(Code(id, customer.CustomerId.Value));
        if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(code))) return null;
        var detail = await OrderAsync(id, customer.CustomerId.Value, ct);
        if (detail is null || !await db.Set<TicketDocument>().AnyAsync(x => x.OrderId == id, ct)) return null;
        return new TicketView(id, detail.Event, detail.SeatLabel, detail.Tier, detail.Order.Amount, detail.Order.Currency, true, null) { Seats = detail.Order.Seats };
    }

    private static IReadOnlyList<BookedSeat> Lines(Order order) => order.Seats.OrderBy(x => x.Label)
        .Select(x => new BookedSeat(x.SeatId.Value, x.Label, x.Tier, x.Price.Amount, x.Price.Currency)).ToArray();
    private static string Labels(Order order) => string.Join(", ", order.Seats.OrderBy(x => x.Label).Select(x => x.Label));
    private static string Tiers(Order order) => string.Join(", ", order.Seats.Select(x => x.Tier).Distinct().Order());

    private string Code(Guid orderId, Guid customerId) => TicketCode.Create(settings, orderId, customerId);
}
