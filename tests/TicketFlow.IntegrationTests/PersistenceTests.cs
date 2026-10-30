using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
public sealed class PersistenceTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migration_round_trips_typed_ids_and_distinct_owned_money_instances()
    {
        await using var db = fixture.CreateContext();
        var show = NewEvent();
        var seat = Seat.Create(show.Id, "A-1", "Front row", Money.Create(40.125m, "JOD").Value).Value;
        var owner = CustomerId.New();
        var hold = Hold.Create(show.Id, seat.Id, owner, Now).Value;
        Assert.True(seat.Reserve(hold, Now).IsSuccess);
        var order = Order.Start(hold, seat, owner, Now).Value;
        db.AddRange(show, seat, hold, order);
        await db.SaveChangesAsync(CancellationToken.None);
        db.ChangeTracker.Clear();
        var persisted = await db.Orders.SingleAsync(x => x.Id == order.Id, CancellationToken.None);
        Assert.Equal(owner, persisted.CustomerId);
        Assert.Equal(Money.Create(40.125m, "JOD").Value, persisted.Total);
        Assert.Equal(OrderStatus.Pending, persisted.Status);
        Assert.NotEmpty(db.Entry(persisted).Property<byte[]>("RowVersion").CurrentValue!);
    }

    [Fact]
    public async Task Rowversion_rejects_a_stale_inventory_writer()
    {
        var show = NewEvent();
        var seat = Seat.Create(show.Id, "A-2", "Stalls", Money.Create(22, "JOD").Value).Value;
        await using (var seed = fixture.CreateContext())
        {
            seed.AddRange(show, seat);
            await seed.SaveChangesAsync(CancellationToken.None);
        }
        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();
        var firstSeat = await first.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None);
        var secondSeat = await second.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None);
        var firstHold = Hold.Create(show.Id, seat.Id, CustomerId.New(), Now).Value;
        var secondHold = Hold.Create(show.Id, seat.Id, CustomerId.New(), Now).Value;
        Assert.True(firstSeat.Reserve(firstHold, Now).IsSuccess);
        Assert.True(secondSeat.Reserve(secondHold, Now).IsSuccess);
        first.Holds.Add(firstHold);
        second.Holds.Add(secondHold);
        await first.SaveChangesAsync(CancellationToken.None);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(CancellationToken.None));
        await using var verify = fixture.CreateContext();
        Assert.False(await verify.Holds.AnyAsync(x => x.Id == secondHold.Id, CancellationToken.None));
        Assert.Equal(firstHold.Id, (await verify.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None)).ActiveHoldId);
    }

    [Fact]
    public async Task Soft_deleted_drafts_are_hidden_and_their_slugs_can_be_reused()
    {
        var original = NewEvent();
        await using var db = fixture.CreateContext();
        db.Events.Add(original);
        await db.SaveChangesAsync(CancellationToken.None);
        Assert.True(original.DeleteDraft().IsSuccess);
        await db.SaveChangesAsync(CancellationToken.None);
        var replacement = Event.Schedule(CustomerId.New(), original.Slug, "Amman After Hours", "The Courtyard", Now.AddDays(20), Now).Value;
        db.Events.Add(replacement);
        await db.SaveChangesAsync(CancellationToken.None);
        Assert.False(await db.Events.AnyAsync(x => x.Id == original.Id, CancellationToken.None));
        Assert.True(await db.Events.IgnoreQueryFilters().AnyAsync(x => x.Id == original.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Two_live_events_cannot_use_the_same_slug()
    {
        await using var db = fixture.CreateContext();
        var original = NewEvent();
        db.Events.Add(original);
        await db.SaveChangesAsync(CancellationToken.None);
        db.Events.Add(Event.Schedule(CustomerId.New(), original.Slug, "Amman After Hours", "The Courtyard", Now.AddDays(20), Now).Value);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Deleting_an_event_cannot_cascade_away_its_inventory()
    {
        await using var db = fixture.CreateContext();
        var show = NewEvent();
        var seat = Seat.Create(show.Id, "C-1", "Balcony", Money.Create(18, "JOD").Value).Value;
        db.AddRange(show, seat);
        await db.SaveChangesAsync(CancellationToken.None);
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM Events WHERE Id = {show.Id.Value}", CancellationToken.None));
        Assert.True(await db.Seats.AnyAsync(x => x.Id == seat.Id, CancellationToken.None));
    }

    private static Event NewEvent() => Event.Schedule(CustomerId.New(), "show-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", Now.AddDays(20), Now).Value;
}
