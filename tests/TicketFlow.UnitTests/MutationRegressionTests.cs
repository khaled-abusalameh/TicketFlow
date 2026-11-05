using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;

namespace TicketFlow.UnitTests;

public sealed class MutationRegressionTests
{
    [Fact]
    public void Owner_can_release_once_but_cannot_release_a_consumed_hold()
    {
        var released = new BookingScenario();
        Assert.True(released.Hold.Release(released.Customer).IsSuccess);
        Assert.Equal(HoldStatus.Released, released.Hold.Status);
        Assert.False(released.Hold.IsActiveAt(released.Now));
        Failure(released.Hold.Release(released.Customer), "hold.not_releasable");
        var consumed = new BookingScenario();
        Assert.True(consumed.Hold.Consume(consumed.Customer, consumed.Now).IsSuccess);
        Failure(consumed.Hold.Release(consumed.Customer), "hold.not_releasable");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000000)]
    public void Money_includes_both_documented_amount_boundaries(decimal amount)
        => Assert.Equal(amount, Money.Create(amount, "JOD").Value.Amount);

    [Theory]
    [InlineData("event")]
    [InlineData("label-empty")]
    [InlineData("label-long")]
    [InlineData("tier-empty")]
    [InlineData("tier-long")]
    [InlineData("price")]
    public void Each_invalid_seat_field_is_rejected_independently(string field)
    {
        var result = Seat.Create(field == "event" ? default : EventId.New(),
            field == "label-empty" ? " " : field == "label-long" ? new string('a', 21) : "A01",
            field == "tier-empty" ? " " : field == "tier-long" ? new string('a', 61) : "Stalls",
            field == "price" ? null! : Money.Create(35, "JOD").Value);
        Failure(result, "seat.details");
    }

    [Fact]
    public void Seat_field_limits_are_inclusive_and_outer_whitespace_is_removed()
    {
        var seat = Seat.Create(EventId.New(), " " + new string('a', 20) + " ", " " + new string('b', 60) + " ", Money.Create(35, "JOD").Value).Value;
        Assert.Equal(new string('a', 20), seat.Label);
        Assert.Equal(new string('b', 60), seat.Tier);
    }

    [Fact]
    public void A_sale_requires_a_nonempty_order_identity()
    {
        var s = new BookingScenario();
        Failure(s.Seat.Sell(s.Hold, default, s.Customer, s.Now), "seat.hold_lost");
        Assert.Null(s.Seat.SoldOrderId);
        Assert.Equal(s.Hold.Id, s.Seat.ActiveHoldId);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("title-empty")]
    [InlineData("title-long")]
    [InlineData("venue-empty")]
    [InlineData("venue-long")]
    public void Each_invalid_event_field_is_rejected_independently(string field)
    {
        var now = DateTimeOffset.UnixEpoch;
        Failure(Event.Schedule(field == "owner" ? default : CustomerId.New(), "event-123",
            field == "title-empty" ? " " : field == "title-long" ? new string('a', 161) : "Show",
            field == "venue-empty" ? " " : field == "venue-long" ? new string('a', 161) : "Hall", now.AddDays(1), now), "event.details");
    }

    [Fact]
    public void Maximum_event_fields_are_valid_but_publication_at_start_time_is_not()
    {
        var now = DateTimeOffset.UnixEpoch;
        var show = Event.Schedule(CustomerId.New(), new string('a', 120), new string('b', 160), new string('c', 160), now.AddDays(1), now).Value;
        Assert.Equal(120, show.Slug.Length);
        Assert.Equal(160, show.Title.Length);
        Assert.Equal(160, show.Venue.Length);
        Failure(show.Publish(1, show.StartsAt), "event.not_publishable");
        Assert.Equal(EventStatus.Draft, show.Status);
    }

    [Fact]
    public void Provider_references_accept_exactly_the_documented_maximum()
    {
        var s = new BookingScenario();
        var reference = new string('r', 120);
        Assert.True(s.Order.Pay(reference, s.Now).IsSuccess);
        Assert.Equal(reference, s.Order.PaymentReference);
        Assert.True(s.Order.RequestRefund().IsSuccess);
        Assert.True(s.Order.ConfirmRefund(reference).IsSuccess);
        Assert.Equal(reference, s.Order.RefundReference);
    }

    [Fact]
    public void Failed_results_cannot_be_read_as_successful_default_values()
    {
        var result = Result<int>.Failure("test.error", "A useful failure");
        Assert.Throws<InvalidOperationException>(() => result.Value);
        Failure(result, "test.error");
    }

    private static void Failure<T>(Result<T> result, string code)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error?.Code);
        Assert.False(string.IsNullOrWhiteSpace(result.Error?.Message));
    }
}
