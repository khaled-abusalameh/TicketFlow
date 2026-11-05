using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Orders;

public sealed class OrderSeat
{
    private OrderSeat() { }
    public OrderId OrderId { get; private set; }
    public SeatId SeatId { get; private set; }
    public HoldId HoldId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string Tier { get; private set; } = string.Empty;
    public Money Price { get; private set; } = null!;
    internal static OrderSeat Create(OrderId orderId, Hold hold, Seat seat) => new()
    {
        OrderId = orderId,
        SeatId = seat.Id,
        HoldId = hold.Id,
        Label = seat.Label,
        Tier = seat.Tier,
        Price = seat.Price with { },
    };
}
