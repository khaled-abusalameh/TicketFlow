namespace TicketFlow.Application.Messaging;

public static class EventKinds
{
    public const string OrderPaid = "order.paid.v1";
    public const string SeatChanged = "seat.changed.v1";
}

public sealed record OrderPaidV1(Guid OrderId, Guid EventId, Guid SeatId, Guid CustomerId, decimal Amount, string Currency, DateTimeOffset PaidAt);
public sealed record SeatChangedV1(Guid EventId, Guid SeatId);
