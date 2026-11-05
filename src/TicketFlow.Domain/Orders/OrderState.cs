using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Orders;

public enum OrderStatus { Pending, Paid, Cancelled, Expired, RefundPending }

// State objects own permitted transitions; Order owns the associated data changes.
internal abstract class OrderState
{
    public virtual Result<OrderStatus> Pay() => Reject();
    public virtual Result<OrderStatus> Cancel() => Reject();
    public virtual Result<OrderStatus> Expire() => Reject();
    public virtual Result<OrderStatus> Refund() => Reject();
    public virtual Result<OrderStatus> RequestRefund() => Reject();

    private static Result<OrderStatus> Reject() => Result<OrderStatus>.Failure("order.transition", "The order does not allow this transition.");

    public static OrderState For(OrderStatus status) => status switch
    {
        OrderStatus.Pending => PendingState.Instance,
        OrderStatus.Paid => PaidState.Instance,
        OrderStatus.RefundPending => RefundPendingState.Instance,
        OrderStatus.Cancelled or OrderStatus.Expired => TerminalState.Instance,
        _ => throw new InvalidOperationException("Unknown persisted order state."),
    };

    private sealed class PendingState : OrderState
    {
        public static readonly PendingState Instance = new();
        public override Result<OrderStatus> Pay() => Result<OrderStatus>.Success(OrderStatus.Paid);
        public override Result<OrderStatus> Cancel() => Result<OrderStatus>.Success(OrderStatus.Cancelled);
        public override Result<OrderStatus> Expire() => Result<OrderStatus>.Success(OrderStatus.Expired);
    }

    private sealed class PaidState : OrderState
    {
        public static readonly PaidState Instance = new();
        public override Result<OrderStatus> RequestRefund() => Result<OrderStatus>.Success(OrderStatus.RefundPending);
    }

    private sealed class RefundPendingState : OrderState
    {
        public static readonly RefundPendingState Instance = new();
        public override Result<OrderStatus> Refund() => Result<OrderStatus>.Success(OrderStatus.Cancelled);
    }

    private sealed class TerminalState : OrderState
    {
        public static readonly TerminalState Instance = new();
    }
}
