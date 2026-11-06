using System.Diagnostics;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using TicketFlow.Application.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Infrastructure.Payments;

// Adapter/decorator isolates provider instability. Retry is safe only because OrderId is the provider idempotency key.
public sealed class ResilientPaymentGateway(IPaymentGateway inner) : IPaymentGateway
{
    public static readonly ActivitySource Activities = new("TicketFlow.Payments");
    private readonly ResiliencePipeline<Result<PaymentReceipt>> pipeline = new ResiliencePipelineBuilder<Result<PaymentReceipt>>()
        .AddTimeout(TimeSpan.FromSeconds(3))
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions<Result<PaymentReceipt>>
        {
            FailureRatio = 0.5,
            MinimumThroughput = 8,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(10),
            ShouldHandle = Failures(),
        })
        .AddRetry(new RetryStrategyOptions<Result<PaymentReceipt>>
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(100),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = Failures(),
        })
        .AddTimeout(TimeSpan.FromSeconds(1))
        .Build();

    public async Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
    {
        using var activity = Activities.StartActivity("payment.charge", ActivityKind.Client);
        try
        {
            var result = await pipeline.ExecuteAsync(async ct => await inner.ChargeAsync(orderId, total, ct), cancellationToken);
            if (!result.IsSuccess) activity?.SetStatus(ActivityStatusCode.Error, result.Error!.Code);
            return result;
        }
        catch (Exception error) when (error is TimeoutRejectedException or BrokenCircuitException && !cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
            return Result<PaymentReceipt>.Failure("payment.unavailable", "The payment simulator is busy. Your hold remains active until its expiry.");
        }
    }

    public Task RefundSeatAsync(Guid refundId, OrderId orderId, SeatId seatId, Money amount, PaymentReceipt receipt, CancellationToken cancellationToken)
        => inner.RefundSeatAsync(refundId, orderId, seatId, amount, receipt, cancellationToken);
    public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken)
        => inner.RefundAsync(orderId, receipt, cancellationToken);

    private static PredicateBuilder<Result<PaymentReceipt>> Failures() => new PredicateBuilder<Result<PaymentReceipt>>()
        .Handle<TimeoutRejectedException>().HandleResult(result => !result.IsSuccess && result.Error!.Code == "payment.unavailable");
}
