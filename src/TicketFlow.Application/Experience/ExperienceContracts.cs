using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;

namespace TicketFlow.Application.Experience;

public sealed record OrderDetails(BookingReceipt Order, EventDetails Event, string SeatLabel, string Tier);
public sealed record SeatTicket(Guid SeatId, string Label, string Tier, decimal Amount, string Currency, bool Ready, string? QrPayload, DateTimeOffset? AdmittedAt);
public sealed record TicketView(Guid OrderId, EventDetails Event, string SeatLabel, string Tier, decimal Amount, string Currency, bool Ready, string? QrPayload)
{
    public IReadOnlyList<BookedSeat> Seats { get; init; } = [];
    public IReadOnlyList<SeatTicket> SeatTickets { get; init; } = [];
}
public sealed record NotificationView(Guid OrderId, string Message, DateTimeOffset CreatedAt);
public sealed record TierSales(Guid EventId, string Tier, string Currency, int Capacity, int Sold);
public sealed record RevenueTotal(string Currency, decimal Amount, int Tickets);
public sealed record SalesDay(DateTime Day, string Currency, decimal Amount, int Tickets);
public sealed record OrganizerEvent(EventDetails Event, string Status);
public sealed record Dashboard(IReadOnlyList<OrganizerEvent> Events, IReadOnlyList<TierSales> Tiers, IReadOnlyList<RevenueTotal> Revenue, IReadOnlyList<SalesDay> Sales);
public interface IExperienceStore
{
    Task<OrderDetails?> OrderAsync(Guid orderId, Guid customerId, CancellationToken ct);
    Task<IReadOnlyList<TicketView>> TicketsAsync(Guid customerId, CancellationToken ct);
    Task<TicketView?> ReadyTicketAsync(Guid orderId, Guid customerId, CancellationToken ct);
    Task<IReadOnlyList<NotificationView>> NotificationsAsync(Guid customerId, CancellationToken ct);
    Task<Dashboard> DashboardAsync(Guid organizerId, CancellationToken ct);
    Task<TicketView?> ValidateTicketAsync(string code, Guid organizerId, CancellationToken ct);
}

