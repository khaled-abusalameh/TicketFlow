using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Orders;

public sealed class Order
{
    private Order() { }

    public OrderId Id { get; private set; }
    public HoldId HoldId { get; private set; }
    public EventId EventId { get; private set; }
    public SeatId SeatId { get; private set; }
    public CustomerId CustomerId { get; private set; }
    public Money Total { get; private set; } = null!;
    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public string? PaymentReference { get; private set; }
    public string? RefundReference { get; private set; }

    public static Result<Order> Start(Hold hold, Seat seat, CustomerId customerId, DateTimeOffset now)
    {
        if (hold.CustomerId != customerId || !hold.IsActiveAt(now) || hold.SeatId != seat.Id
            || seat.ActiveHoldId != hold.Id || seat.SoldOrderId is not null)
        {
            return Result<Order>.Failure("order.hold", "Checkout requires your current active seat hold.");
        }
        return Result<Order>.Success(new Order
        {
            Id = OrderId.New(),
            HoldId = hold.Id,
            EventId = hold.EventId,
            SeatId = hold.SeatId,
            CustomerId = customerId,
            Total = seat.Price with { },
            CreatedAt = now.ToUniversalTime(),
            ExpiresAt = hold.ExpiresAt,
        });
    }

    public Result<Unit> Pay(string paymentReference, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(paymentReference) || paymentReference.Length > 120)
        {
            return Result<Unit>.Failure("order.payment_reference", "A valid provider payment reference is required.");
        }
        if (now >= ExpiresAt)
        {
            return Result<Unit>.Failure("order.expired", "The hold expired before payment was confirmed.");
        }
        var next = OrderState.For(Status).Pay();
        if (!next.IsSuccess) return Result<Unit>.Failure(next.Error!);
        Status = next.Value;
        PaymentReference = paymentReference;
        PaidAt = now.ToUniversalTime();
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Cancel() => Transition(OrderState.For(Status).Cancel());

    public Result<Unit> Expire(DateTimeOffset now) => now < ExpiresAt
        ? Result<Unit>.Failure("order.not_expired", "The payment window is still open.")
        : Transition(OrderState.For(Status).Expire());

    public Result<Unit> ConfirmRefund(string refundReference)
    {
        if (string.IsNullOrWhiteSpace(refundReference) || refundReference.Length > 120)
            return Result<Unit>.Failure("order.refund_reference", "A provider refund reference is required.");
        var next = OrderState.For(Status).Refund();
        if (!next.IsSuccess) return Result<Unit>.Failure(next.Error!);
        Status = next.Value;
        RefundReference = refundReference;
        return Result<Unit>.Success(Unit.Value);
    }

    private Result<Unit> Transition(Result<OrderStatus> next)
    {
        if (!next.IsSuccess) return Result<Unit>.Failure(next.Error!);
        Status = next.Value;
        return Result<Unit>.Success(Unit.Value);
    }
}
