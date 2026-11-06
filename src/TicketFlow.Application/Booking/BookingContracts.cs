using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Booking;

public sealed record HoldCommand(EventId EventId, SeatId SeatId, CustomerId CustomerId, Guid IdempotencyKey, IReadOnlyList<SeatId>? SeatIds = null);
public sealed record BookedSeat(Guid SeatId, string Label, string Tier, decimal Amount, string Currency);
public sealed record BookingReceipt(Guid OrderId, Guid HoldId, Guid SeatId, DateTimeOffset ExpiresAt, decimal Amount, string Currency, string Status)
{
    public IReadOnlyList<BookedSeat> Seats { get; init; } = [];
}
public sealed record PaymentReceipt(string Reference);

public interface IBookingStore
{
    Task<Result<BookingReceipt>> HoldAsync(HoldCommand command, CancellationToken cancellationToken);
    Task<Result<BookingReceipt>> BeginPaymentAsync(OrderId orderId, CustomerId customerId, Guid idempotencyKey, CancellationToken cancellationToken);
    Task<Result<BookingReceipt>> CompletePaymentAsync(OrderId orderId, CustomerId customerId, string reference, CancellationToken cancellationToken);
    Task<Result<BookingReceipt>> GetOrderAsync(OrderId orderId, CustomerId customerId, CancellationToken cancellationToken);
}

public interface IPaymentGateway
{
    // The provider's idempotency key is the order ID, regardless of client retries.
    Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken);
    Task RefundSeatAsync(Guid refundId, OrderId orderId, SeatId seatId, Money amount, PaymentReceipt receipt, CancellationToken cancellationToken)
        => throw new NotSupportedException("This provider does not support partial refunds.");
    Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken);
}
