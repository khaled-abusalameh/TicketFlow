using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;

namespace TicketFlow.UnitTests;

public sealed class OrderTests
{
    [Fact]
    public void Checkout_cannot_use_another_customers_hold()
    {
        var scenario = new BookingScenario();
        Assert.False(Order.Start(scenario.Hold, scenario.Seat, CustomerId.New(), scenario.Now).IsSuccess);
    }

    [Fact]
    public void Payment_records_a_price_snapshot_reference_and_utc_timestamp_once()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Order.Pay("sim-pay-42", scenario.Now).IsSuccess);
        Assert.False(scenario.Order.Pay("sim-pay-43", scenario.Now).IsSuccess);
        Assert.Equal(OrderStatus.Paid, scenario.Order.Status);
        Assert.Equal("sim-pay-42", scenario.Order.PaymentReference);
        Assert.Equal(scenario.Seat.Price, scenario.Order.Total);
        Assert.NotSame(scenario.Seat.Price, scenario.Order.Total);
        Assert.Equal(scenario.Now, scenario.Order.PaidAt);
    }

    [Fact]
    public void Payment_at_the_expiry_boundary_is_rejected_without_mutation()
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Order.Pay("sim-pay-late", scenario.Order.ExpiresAt).IsSuccess);
        Assert.Equal(OrderStatus.Pending, scenario.Order.Status);
        Assert.Null(scenario.Order.PaymentReference);
    }

    [Fact]
    public void Cancelled_orders_cannot_be_paid_or_expired()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Order.Cancel().IsSuccess);
        Assert.False(scenario.Order.Pay("sim-pay-cancelled", scenario.Now).IsSuccess);
        Assert.False(scenario.Order.Expire(scenario.Order.ExpiresAt).IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, scenario.Order.Status);
    }

    [Fact]
    public void Expiry_worker_cannot_expire_a_live_payment_window()
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Order.Expire(scenario.Order.ExpiresAt.AddTicks(-1)).IsSuccess);
        Assert.True(scenario.Order.Expire(scenario.Order.ExpiresAt).IsSuccess);
        Assert.False(scenario.Order.Pay("sim-pay-expired", scenario.Now).IsSuccess);
        Assert.Equal(OrderStatus.Expired, scenario.Order.Status);
    }

    [Fact]
    public void A_paid_order_requires_a_confirmed_refund_before_cancellation()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Order.Pay("sim-pay-refund", scenario.Now).IsSuccess);
        Assert.False(scenario.Order.Cancel().IsSuccess);
        Assert.False(scenario.Order.Expire(scenario.Order.ExpiresAt).IsSuccess);
        Assert.False(scenario.Order.ConfirmRefund("").IsSuccess);
        Assert.False(scenario.Order.ConfirmRefund("sim-refund-42").IsSuccess);
        Assert.True(scenario.Order.RequestRefund().IsSuccess);
        Assert.Equal(OrderStatus.RefundPending, scenario.Order.Status);
        Assert.False(scenario.Order.Pay("late-payment", scenario.Now).IsSuccess);
        Assert.False(scenario.Order.Cancel().IsSuccess);
        Assert.False(scenario.Order.Expire(scenario.Order.ExpiresAt).IsSuccess);
        Assert.False(scenario.Order.RequestRefund().IsSuccess);
        Assert.True(scenario.Order.ConfirmRefund("sim-refund-42").IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, scenario.Order.Status);
        Assert.Equal("sim-refund-42", scenario.Order.RefundReference);
    }

    [Fact]
    public void Unpaid_and_terminal_orders_cannot_request_a_refund()
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Order.RequestRefund().IsSuccess);
        scenario.Order.Cancel();
        Assert.False(scenario.Order.RequestRefund().IsSuccess);
        Assert.False(scenario.Order.ConfirmRefund("sim-refund-invalid").IsSuccess);
    }

    [Fact]
    public void Refunding_old_sale_cannot_release_a_new_hold_or_sale()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Seat.Sell(scenario.Hold, scenario.Order.Id, scenario.Customer, scenario.Now).IsSuccess);
        Assert.False(scenario.Seat.ReleaseSale(OrderId.New()).IsSuccess);
        Assert.True(scenario.Seat.ReleaseSale(scenario.Order.Id).IsSuccess);
        var successor = TicketFlow.Domain.Booking.Hold.Create(scenario.Seat.EventId, scenario.Seat.Id, CustomerId.New(), scenario.Now).Value;
        Assert.True(scenario.Seat.Reserve(successor, scenario.Now).IsSuccess);
        Assert.False(scenario.Seat.ReleaseSale(scenario.Order.Id).IsSuccess);
        Assert.Equal(successor.Id, scenario.Seat.ActiveHoldId);
        var newOrder = OrderId.New();
        Assert.True(scenario.Seat.Sell(successor, newOrder, successor.CustomerId, scenario.Now).IsSuccess);
        Assert.False(scenario.Seat.ReleaseSale(scenario.Order.Id).IsSuccess);
        Assert.Equal(newOrder, scenario.Seat.SoldOrderId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_payment_reference_is_an_expected_failure(string reference)
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Order.Pay(reference, scenario.Now).IsSuccess);
        Assert.Equal(OrderStatus.Pending, scenario.Order.Status);
    }
}
