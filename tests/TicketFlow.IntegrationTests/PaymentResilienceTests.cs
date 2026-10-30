using TicketFlow.Application.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Payments;

namespace TicketFlow.IntegrationTests;

public sealed class PaymentResilienceTests
{
    [Fact]
    public async Task Transient_provider_failures_retry_with_the_same_order_idempotency_key()
    {
        var provider = new Provider(2);
        var gateway = new ResilientPaymentGateway(provider);
        var order = OrderId.New();
        var result = await gateway.ChargeAsync(order, Money.Create(35, "JOD").Value, CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(3, provider.Orders.Count);
        Assert.All(provider.Orders, id => Assert.Equal(order, id));
    }

    [Fact]
    public async Task A_failing_provider_opens_the_circuit_and_stops_additional_calls()
    {
        var provider = new Provider(int.MaxValue);
        var gateway = new ResilientPaymentGateway(provider);
        for (var attempt = 0; attempt < 8; attempt++)
            Assert.False((await gateway.ChargeAsync(OrderId.New(), Money.Create(35, "JOD").Value, CancellationToken.None)).IsSuccess);
        var before = provider.Orders.Count;
        Assert.False((await gateway.ChargeAsync(OrderId.New(), Money.Create(35, "JOD").Value, CancellationToken.None)).IsSuccess);
        Assert.Equal(before, provider.Orders.Count);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_retried_or_translated_into_a_provider_failure()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var provider = new Provider(0);
        var gateway = new ResilientPaymentGateway(provider);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gateway.ChargeAsync(OrderId.New(), Money.Create(35, "JOD").Value, cancelled.Token));
        Assert.Empty(provider.Orders);
    }

    private sealed class Provider(int failures) : IPaymentGateway
    {
        public List<OrderId> Orders { get; } = [];
        public Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Orders.Add(orderId);
            return Task.FromResult(Orders.Count <= failures ? Result<PaymentReceipt>.Failure("payment.unavailable", "Injected transient failure.")
                : Result<PaymentReceipt>.Success(new PaymentReceipt("sim-" + orderId)));
        }
        public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task A_slow_provider_is_cancelled_by_the_timeout_budget()
    {
        var provider = new SlowProvider();
        var result = await new ResilientPaymentGateway(provider).ChargeAsync(OrderId.New(), Money.Create(35, "JOD").Value, CancellationToken.None);
        Assert.Equal("payment.unavailable", result.Error?.Code);
        Assert.True(provider.ObservedCancellation);
    }

    private sealed class SlowProvider : IPaymentGateway
    {
        public bool ObservedCancellation { get; private set; }
        public async Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
        {
            try { await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken); }
            catch (OperationCanceledException) { ObservedCancellation = true; throw; }
            return Result<PaymentReceipt>.Success(new PaymentReceipt("unused"));
        }
        public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
