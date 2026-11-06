using TicketFlow.Application.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Infrastructure.Payments;

// A deterministic receipt models an idempotent provider. No card data or real funds exist.
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    public Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<PaymentReceipt>.Success(new PaymentReceipt("sim-" + orderId)));
    }

    public Task RefundSeatAsync(Guid refundId, OrderId orderId, SeatId seatId, Money amount, PaymentReceipt receipt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (refundId == Guid.Empty || amount.Amount < 0) throw new ArgumentException("Invalid seat refund.");
        return Task.CompletedTask; // Simulator only; refundId is stable across recovery and retries.
    }
    public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
