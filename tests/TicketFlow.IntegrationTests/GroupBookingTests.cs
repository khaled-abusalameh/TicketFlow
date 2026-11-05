using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class GroupBookingTests(SqlServerFixture fixture)
{
    private readonly Clock clock = new();
    private SqlBookingStore Store(ReservationMode mode = ReservationMode.Pessimistic) => new(new Factory(fixture), clock, mode, new RedisSeatLeases(fixture.Redis));
    private static HoldCommand Command(Event show, IEnumerable<Seat> seats, CustomerId? customer = null, Guid? key = null)
    {
        var ids = seats.Select(x => x.Id).ToArray();
        return new(show.Id, ids[0], customer ?? CustomerId.New(), key ?? Guid.NewGuid(), ids);
    }

    [Theory]
    [InlineData(ReservationMode.Pessimistic)]
    [InlineData(ReservationMode.Optimistic)]
    [InlineData(ReservationMode.RedisTtl)]
    public async Task Overlapping_groups_have_one_winner_and_never_leave_partial_holds(ReservationMode mode)
    {
        var (show, seats) = await Seed();
        var store = Store(mode);
        var results = await Task.WhenAll(store.HoldAsync(Command(show, seats.Take(2)), CancellationToken.None),
            store.HoldAsync(Command(show, seats.Skip(1).Reverse()), CancellationToken.None));
        var winner = Assert.Single(results, x => x.IsSuccess);
        Assert.Equal(2, winner.Value.Seats.Count);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Orders.CountAsync(x => x.EventId == show.Id));
        Assert.Equal(2, await db.Holds.CountAsync(x => x.EventId == show.Id));
        Assert.Equal(2, await db.Seats.CountAsync(x => x.EventId == show.Id && x.ActiveHoldId != null));
        // A failed group must also release any partial Redis leases, not merely SQL rows.
        var remaining = await db.Seats.SingleAsync(x => x.EventId == show.Id && x.ActiveHoldId == null);
        Assert.True((await store.HoldAsync(Command(show, [remaining]), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Reordered_retry_and_concurrent_payment_create_one_order_charge_result_and_projection()
    {
        var (show, seats) = await Seed();
        var store = Store();
        var customer = CustomerId.New();
        var key = Guid.NewGuid();
        var held = await store.HoldAsync(Command(show, seats, customer, key), CancellationToken.None);
        Assert.True(held.IsSuccess, held.Error?.Message);
        Assert.Equal(60m, held.Value.Amount);
        var replay = await store.HoldAsync(Command(show, seats.Reverse(), customer, key), CancellationToken.None);
        Assert.Equal(held.Value.OrderId, replay.Value.OrderId);
        Assert.Equal("idempotency.conflict", (await store.HoldAsync(Command(show, seats.Take(2), customer, key), CancellationToken.None)).Error?.Code);
        var orderId = new OrderId(held.Value.OrderId);
        var paid = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => store.CompletePaymentAsync(orderId, customer, "group-payment", CancellationToken.None)));
        Assert.All(paid, result => Assert.True(result.IsSuccess, result.Error?.Message));
        await using var db = fixture.CreateContext();
        Assert.Equal(3, await db.Seats.CountAsync(x => x.SoldOrderId == orderId));
        var message = Assert.Single(await db.Set<OutboxMessage>().Where(x => x.Kind == EventKinds.OrderPaid && x.Payload.Contains(held.Value.OrderId.ToString())).ToListAsync());
        var consumer = new ProjectionConsumer(new Factory(fixture), clock);
        foreach (var name in new[] { "tickets", "notifications", "analytics" })
        {
            await consumer.HandleAsync(name, message.Id, message.Kind, System.Text.Encoding.UTF8.GetBytes(message.Payload), null, CancellationToken.None);
            await consumer.HandleAsync(name, Guid.NewGuid(), message.Kind, System.Text.Encoding.UTF8.GetBytes(message.Payload), null, CancellationToken.None);
        }
        Assert.Equal(1, await db.Set<TicketDocument>().CountAsync(x => x.OrderId == orderId.Value));
        Assert.Equal(60m, (await db.Set<RevenueFact>().SingleAsync(x => x.OrderId == orderId.Value)).Amount);
        var experience = new SqlExperienceStore(new Factory(fixture), new JwtSettings("test", "test", new byte[64]), clock);
        var ticket = Assert.Single(await experience.TicketsAsync(customer.Value, CancellationToken.None));
        Assert.Equal(3, ticket.Seats.Count);
        Assert.All(seats, seat => Assert.Contains(seat.Label, ticket.SeatLabel));
        Assert.Null(ticket.QrPayload);
        Assert.Equal(3, ticket.SeatTickets.Count);
        Assert.Equal(3, ticket.SeatTickets.Select(t => t.QrPayload).Distinct().Count());
        foreach (var seatTicket in ticket.SeatTickets)
        {
            var validated = await experience.ValidateTicketAsync(seatTicket.QrPayload!, show.OrganizerId.Value, CancellationToken.None);
            Assert.NotNull(validated); Assert.Single(validated.Seats); Assert.Equal(seatTicket.Amount, validated.Amount);
        }
        var dashboard = await experience.DashboardAsync(show.OrganizerId.Value, CancellationToken.None);
        Assert.Equal(3, Assert.Single(dashboard.Revenue).Tickets);
        Assert.Equal(60m, Assert.Single(dashboard.Revenue).Amount);
        Assert.Equal(3, Assert.Single(dashboard.Sales).Tickets);
    }

    [Fact]
    public async Task Expiry_releases_the_entire_group_and_does_not_release_a_reheld_secondary_seat()
    {
        var (show, seats) = await Seed();
        var store = Store();
        var owner = CustomerId.New();
        var held = await store.HoldAsync(Command(show, seats, owner), CancellationToken.None);
        clock.Advance(Hold.Duration);
        var next = await store.HoldAsync(Command(show, [seats[1]]), CancellationToken.None);
        Assert.True(next.IsSuccess);
        var expiry = new HoldExpiryWorker(new Factory(fixture), clock);
        Assert.True(await expiry.ExpireAsync(new HoldId(held.Value.HoldId), CancellationToken.None));
        Assert.False(await expiry.ExpireAsync(new HoldId(held.Value.HoldId), CancellationToken.None));
        Assert.False((await store.CompletePaymentAsync(new OrderId(held.Value.OrderId), owner, "late", CancellationToken.None)).IsSuccess);
        await using var db = fixture.CreateContext();
        Assert.Equal(OrderStatus.Expired, (await db.Orders.SingleAsync(x => x.Id == new OrderId(held.Value.OrderId))).Status);
        var active = Assert.Single(await db.Seats.Where(x => x.EventId == show.Id && x.ActiveHoldId != null).ToListAsync());
        Assert.Equal(new HoldId(next.Value.HoldId), active.ActiveHoldId);
        Assert.Equal(0, await db.Seats.CountAsync(x => x.EventId == show.Id && x.SoldOrderId != null));
    }

    [Fact]
    public async Task Foreign_and_mixed_currency_selections_have_no_partial_writes()
    {
        var (show, seats) = await Seed();
        var (_, other) = await Seed();
        var store = Store();
        Assert.Equal("seat.not_found", (await store.HoldAsync(Command(show, [seats[0], other[0]]), CancellationToken.None)).Error?.Code);
        var usd = Seat.Create(show.Id, "USD01", "Other", Money.Create(20, "USD").Value).Value;
        await using var db = fixture.CreateContext();
        db.Add(usd); await db.SaveChangesAsync();
        Assert.Equal("money.currency_mismatch", (await store.HoldAsync(Command(show, [seats[0], usd]), CancellationToken.None)).Error?.Code);
        Assert.Equal(0, await db.Orders.CountAsync(x => x.EventId == show.Id));
        Assert.Equal(0, await db.Seats.CountAsync(x => x.EventId == show.Id && x.ActiveHoldId != null));
    }

    [Fact]
    public async Task Group_validation_and_other_customer_checks_protect_every_seat()
    {
        var (show, seats) = await Seed();
        var store = Store();
        var bad = Command(show, [seats[0], seats[0]]);
        Assert.Equal("booking.validation", (await store.HoldAsync(bad, CancellationToken.None)).Error?.Code);
        var held = await store.HoldAsync(Command(show, seats), CancellationToken.None);
        var stranger = CustomerId.New(); var id = new OrderId(held.Value.OrderId);
        Assert.Equal("order.not_found", (await store.GetOrderAsync(id, stranger, CancellationToken.None)).Error?.Code);
        Assert.Equal("order.not_found", (await store.BeginPaymentAsync(id, stranger, Guid.NewGuid(), CancellationToken.None)).Error?.Code);
        Assert.Equal("order.not_found", (await store.CompletePaymentAsync(id, stranger, "denied", CancellationToken.None)).Error?.Code);
    }

    private async Task<(Event Show, Seat[] Seats)> Seed()
    {
        var now = clock.GetUtcNow();
        var show = Event.Schedule(CustomerId.New(), "group-" + Guid.NewGuid().ToString("N"), "Group night", "Amman", now.AddDays(20), now).Value;
        var seats = Enumerable.Range(1, 3).Select(i => Seat.Create(show.Id, "A0" + i, "Stalls", Money.Create(i * 10, "JOD").Value).Value).ToArray();
        show.Publish(seats.Length, now);
        await using var db = fixture.CreateContext(); db.Add(show); db.AddRange(seats); await db.SaveChangesAsync();
        return (show, seats);
    }
    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    { public TicketFlowDbContext CreateDbContext() => fixture.CreateContext(); }
    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
