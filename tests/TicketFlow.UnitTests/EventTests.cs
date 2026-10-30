using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;

namespace TicketFlow.UnitTests;

public sealed class EventTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_published_event_cannot_be_soft_deleted_as_a_draft()
    {
        var show = CreateEvent();
        Assert.False(show.Publish(0, Now).IsSuccess);
        Assert.True(show.Publish(500, Now).IsSuccess);
        Assert.False(show.DeleteDraft().IsSuccess);
        Assert.False(show.Publish(500, Now).IsSuccess);
        Assert.Equal(EventStatus.Published, show.Status);
        Assert.False(show.IsDeleted);
    }

    [Fact]
    public void A_deleted_draft_cannot_be_published()
    {
        var show = CreateEvent();
        Assert.True(show.DeleteDraft().IsSuccess);
        Assert.False(show.Publish(500, Now).IsSuccess);
    }

    [Theory]
    [InlineData("Has Spaces")]
    [InlineData("invalid/slug")]
    [InlineData("")]
    public void Slugs_must_be_safe_for_event_urls(string slug)
        => Assert.False(Event.Schedule(CustomerId.New(), slug, "Amman After Hours", "The Courtyard", Now.AddDays(20), Now).IsSuccess);

    [Fact]
    public void An_event_cannot_be_scheduled_in_the_past()
        => Assert.False(Event.Schedule(CustomerId.New(), "amman-after-hours", "Amman After Hours", "The Courtyard", Now, Now).IsSuccess);

    private static Event CreateEvent() => Event.Schedule(CustomerId.New(), "amman-after-hours", "Amman After Hours", "The Courtyard", Now.AddDays(20), Now).Value;
}
