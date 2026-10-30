using TicketFlow.Application.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Infrastructure.Payments;

public sealed class UnstablePaymentSimulator : IPaymentGateway
{
    private readonly double failureProbability;
    private readonly TimeSpan latency;

    public UnstablePaymentSimulator(double failureProbability = 0.15, TimeSpan? latency = null)
    {
        if (failureProbability is < 0 or > 1 || double.IsNaN(failureProbability)) throw new ArgumentOutOfRangeException(nameof(failureProbability));
        this.failureProbability = failureProbability;
        this.latency = latency ?? TimeSpan.FromMilliseconds(50);
    }

    public async Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
    {
        await Task.Delay(latency, cancellationToken);
        return Random.Shared.NextDouble() < failureProbability
            ? Result<PaymentReceipt>.Failure("payment.unavailable", "The payment simulator is temporarily unavailable. Retry with the same key.")
            : Result<PaymentReceipt>.Success(new PaymentReceipt("sim-" + orderId));
    }

    public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask; // No real funds exist; the deterministic provider reference makes retries side-effect-free.
    }
}
