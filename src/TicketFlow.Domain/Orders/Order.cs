using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Orders;

public sealed class Order
{
    private Order() { }

    public const int MaximumSeats = 10;
    private readonly List<OrderSeat> seats = [];
    public IReadOnlyList<OrderSeat> Seats => seats;
    public int SeatCount { get; private set; } = 1;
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
        => StartGroup([(hold, seat)], customerId, now);

    public static Result<Order> StartGroup(IReadOnlyList<(Hold Hold, Seat Seat)> selection, CustomerId customerId, DateTimeOffset now)
    {
        if (selection.Count is < 1 or > MaximumSeats || selection.Select(x => x.Seat.Id).Distinct().Count() != selection.Count)
            return Result<Order>.Failure("booking.validation", "Choose 1–10 distinct seats.");
        var first = selection[0];
        var total = Money.Create(0, first.Seat.Price.Currency).Value;
        foreach (var (hold, seat) in selection)
        {
            if (hold.CustomerId != customerId || !hold.IsActiveAt(now) || hold.SeatId != seat.Id
                || seat.ActiveHoldId != hold.Id || seat.SoldOrderId is not null
                || hold.EventId != first.Hold.EventId || seat.EventId != first.Hold.EventId || hold.ExpiresAt != first.Hold.ExpiresAt)
                return Result<Order>.Failure("order.hold", "Checkout requires your current active holds for one event and one expiry.");
            var sum = total.Add(seat.Price);
            if (!sum.IsSuccess) return Result<Order>.Failure(sum.Error!);
            total = sum.Value;
        }
        var order = new Order
        {
            Id = OrderId.New(),
            HoldId = first.Hold.Id,
            EventId = first.Hold.EventId,
            SeatId = first.Seat.Id,
            CustomerId = customerId,
            Total = total,
            CreatedAt = now.ToUniversalTime(),
            ExpiresAt = first.Hold.ExpiresAt,
            SeatCount = selection.Count,
        };
        foreach (var (hold, seat) in selection) order.seats.Add(OrderSeat.Create(order.Id, hold, seat));
        return Result<Order>.Success(order);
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

    public Result<Unit> RequestRefund() => Transition(OrderState.For(Status).RequestRefund());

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
