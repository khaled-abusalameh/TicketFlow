using TicketFlow.Application.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.UnitTests;

public sealed class BookingServiceTests
{
    [Fact]
    public async Task Invalid_idempotency_keys_do_not_reach_storage()
    {
        var store = new FakeStore();
        var service = new BookingService(store, new FakePayments());
        var result = await service.HoldAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "not-a-uuid", CancellationToken.None);
        Assert.Equal("booking.validation", result.Error?.Code);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task Replayed_paid_orders_do_not_charge_the_provider_again()
    {
        var store = new FakeStore { Status = "Paid" };
        var payments = new FakePayments();
        var result = await new BookingService(store, payments).PayAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString(), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(0, payments.Charges);
    }

    [Fact]
    public async Task Provider_failure_does_not_mark_the_order_paid()
    {
        var store = new FakeStore();
        var payments = new FakePayments { Fail = true };
        var result = await new BookingService(store, payments).PayAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString(), CancellationToken.None);
        Assert.Equal("payment.unavailable", result.Error?.Code);
        Assert.Equal(0, store.Completions);
    }

    [Fact]
    public async Task A_lost_hold_after_provider_response_requests_compensation()
    {
        var store = new FakeStore { LoseHold = true };
        var payments = new FakePayments();
        var result = await new BookingService(store, payments).PayAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString(), CancellationToken.None);
        Assert.False(result.IsSuccess);
        Assert.Equal(1, payments.Refunds);
    }

    [Fact]
    public async Task Invalid_groups_are_rejected_before_storage()
    {
        var same = Guid.NewGuid();
        Guid[]?[] invalid = [null, [], [Guid.Empty], [same, same], Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray()];
        var store = new FakeStore();
        var service = new BookingService(store, new FakePayments());
        foreach (var ids in invalid)
            Assert.Equal("booking.validation", (await service.HoldGroupAsync(Guid.NewGuid(), ids, Guid.NewGuid(), Guid.NewGuid().ToString(), CancellationToken.None)).Error?.Code);
        Assert.Equal(0, store.Calls);
    }

    private sealed class FakePayments : IPaymentGateway
    {
        public int Charges { get; private set; }
        public int Refunds { get; private set; }
        public bool Fail { get; init; }
        public Task<Result<PaymentReceipt>> ChargeAsync(OrderId orderId, Money total, CancellationToken cancellationToken)
        {
            Charges++;
            return Task.FromResult(Fail ? Result<PaymentReceipt>.Failure("payment.unavailable", "Try again.") : Result<PaymentReceipt>.Success(new PaymentReceipt("sim-" + orderId)));
        }
        public Task RefundAsync(OrderId orderId, PaymentReceipt receipt, CancellationToken cancellationToken)
        {
            Refunds++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStore : IBookingStore
    {
        public int Calls { get; private set; }
        public int Completions { get; private set; }
        public string Status { get; init; } = "Pending";
        public bool LoseHold { get; init; }
        public Task<Result<BookingReceipt>> HoldAsync(HoldCommand command, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result<BookingReceipt>.Failure("unused", "Unused fake path."));
        }
        public Task<Result<BookingReceipt>> BeginPaymentAsync(OrderId orderId, CustomerId customerId, Guid idempotencyKey, CancellationToken cancellationToken)
            => Task.FromResult(Result<BookingReceipt>.Success(new BookingReceipt(orderId.Value, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(10), 30, "JOD", Status)));
        public Task<Result<BookingReceipt>> CompletePaymentAsync(OrderId orderId, CustomerId customerId, string reference, CancellationToken cancellationToken)
        {
            Completions++;
            return Task.FromResult(Result<BookingReceipt>.Failure(LoseHold ? "seat.hold_lost" : "unused", "Hold lost."));
        }
        public Task<Result<BookingReceipt>> GetOrderAsync(OrderId orderId, CustomerId customerId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
