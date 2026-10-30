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

    public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
