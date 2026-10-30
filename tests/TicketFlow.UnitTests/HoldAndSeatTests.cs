using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.UnitTests;

public sealed class HoldAndSeatTests
{
    [Fact]
    public void Holds_expire_at_exactly_ten_minutes_and_never_before_creation()
    {
        var scenario = new BookingScenario();
        Assert.Equal(TimeSpan.FromMinutes(10), scenario.Hold.ExpiresAt - scenario.Hold.CreatedAt);
        Assert.False(scenario.Hold.IsActiveAt(scenario.Now.AddTicks(-1)));
        Assert.True(scenario.Hold.IsActiveAt(scenario.Hold.ExpiresAt.AddTicks(-1)));
        Assert.False(scenario.Hold.IsActiveAt(scenario.Hold.ExpiresAt));
    }

    [Fact]
    public void Another_customer_cannot_consume_or_release_a_hold()
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Hold.Consume(CustomerId.New(), scenario.Now).IsSuccess);
        Assert.False(scenario.Hold.Release(CustomerId.New()).IsSuccess);
        Assert.Equal(HoldStatus.Active, scenario.Hold.Status);
    }

    [Fact]
    public void Consuming_a_hold_is_a_one_time_transition()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Hold.Consume(scenario.Customer, scenario.Now).IsSuccess);
        Assert.False(scenario.Hold.Consume(scenario.Customer, scenario.Now).IsSuccess);
        Assert.False(scenario.Hold.IsActiveAt(scenario.Now));
    }

    [Fact]
    public void An_active_reservation_cannot_be_overwritten()
    {
        var scenario = new BookingScenario();
        var competitor = Hold.Create(scenario.Seat.EventId, scenario.Seat.Id, CustomerId.New(), scenario.Now).Value;
        Assert.Equal("seat.unavailable", scenario.Seat.Reserve(competitor, scenario.Now).Error?.Code);
        Assert.Equal(scenario.Hold.Id, scenario.Seat.ActiveHoldId);
    }

    [Fact]
    public void Expired_inventory_can_be_reheld_but_stale_release_cannot_clear_the_new_hold()
    {
        var scenario = new BookingScenario();
        var now = scenario.Hold.ExpiresAt;
        var next = Hold.Create(scenario.Seat.EventId, scenario.Seat.Id, CustomerId.New(), now).Value;
        Assert.True(scenario.Seat.Reserve(next, now).IsSuccess);
        Assert.False(scenario.Seat.Release(scenario.Hold.Id).IsSuccess);
        Assert.Equal(next.Id, scenario.Seat.ActiveHoldId);
    }

    [Fact]
    public void A_sold_seat_cannot_be_held_or_sold_again()
    {
        var scenario = new BookingScenario();
        Assert.True(scenario.Seat.Sell(scenario.Hold, scenario.Order.Id, scenario.Customer, scenario.Now).IsSuccess);
        Assert.False(scenario.Seat.Sell(scenario.Hold, OrderId.New(), scenario.Customer, scenario.Now).IsSuccess);
        var future = scenario.Hold.ExpiresAt;
        var competitor = Hold.Create(scenario.Seat.EventId, scenario.Seat.Id, CustomerId.New(), future).Value;
        Assert.False(scenario.Seat.Reserve(competitor, future).IsSuccess);
        Assert.Equal(scenario.Order.Id, scenario.Seat.SoldOrderId);
    }

    [Fact]
    public void An_expired_hold_cannot_authorize_a_sale()
    {
        var scenario = new BookingScenario();
        Assert.False(scenario.Seat.Sell(scenario.Hold, scenario.Order.Id, scenario.Customer, scenario.Hold.ExpiresAt).IsSuccess);
        Assert.Null(scenario.Seat.SoldOrderId);
    }

    [Fact]
    public void A_hold_for_another_seat_cannot_be_used()
    {
        var scenario = new BookingScenario();
        var other = Seat.Create(scenario.Seat.EventId, "B-15", "Stalls", scenario.Seat.Price).Value;
        Assert.False(other.Reserve(scenario.Hold, scenario.Now).IsSuccess);
    }

    [Fact]
    public void Empty_identifiers_cannot_create_a_hold()
        => Assert.False(Hold.Create(default, SeatId.New(), CustomerId.New(), DateTimeOffset.UtcNow).IsSuccess);
}
