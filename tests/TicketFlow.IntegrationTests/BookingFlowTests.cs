using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Booking;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Payments;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class BookingFlowTests(SqlServerFixture fixture)
{
    private readonly ManualClock clock = new();
    private SqlBookingStore Store => new(new ContextFactory(fixture), clock);

    [Fact]
    public async Task Expiry_persists_terminal_order_state_and_is_safe_to_repeat()
    {
        var (show, seat) = await SeedAsync();
        var held = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), CancellationToken.None);
        clock.Advance(Hold.Duration);
        var expiry = new HoldExpiryWorker(new ContextFactory(fixture), clock);
        Assert.True(await expiry.ExpireAsync(new HoldId(held.Value.HoldId), CancellationToken.None));
        Assert.False(await expiry.ExpireAsync(new HoldId(held.Value.HoldId), CancellationToken.None));
        await using var db = fixture.CreateContext();
        Assert.Null((await db.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None)).ActiveHoldId);
        Assert.Equal(OrderStatus.Expired, (await db.Orders.SingleAsync(x => x.Id == new OrderId(held.Value.OrderId), CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Delayed_expiry_cleanup_never_releases_a_new_customers_hold()
    {
        var (show, seat) = await SeedAsync();
        var old = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), CancellationToken.None);
        clock.Advance(Hold.Duration);
        var next = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), CancellationToken.None);
        Assert.True(next.IsSuccess);
        Assert.True(await new HoldExpiryWorker(new ContextFactory(fixture), clock).ExpireAsync(new HoldId(old.Value.HoldId), CancellationToken.None));
        await using var db = fixture.CreateContext();
        Assert.Equal(new HoldId(next.Value.HoldId), (await db.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None)).ActiveHoldId);
    }

    [Fact]
    public async Task A_hold_retry_replays_one_order_and_reusing_its_key_for_another_seat_fails()
    {
        var (show, seat) = await SeedAsync();
        var command = new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid());
        var first = await Store.HoldAsync(command, CancellationToken.None);
        var replay = await Store.HoldAsync(command, CancellationToken.None);
        Assert.True(first.IsSuccess, first.Error?.Message);
        Assert.Equivalent(first.Value, replay.Value, strict: true);
        var changed = await Store.HoldAsync(command with { SeatId = SeatId.New() }, CancellationToken.None);
        Assert.Equal("idempotency.conflict", changed.Error?.Code);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Orders.CountAsync(x => x.SeatId == seat.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Successful_payment_atomically_sells_inventory_consumes_hold_and_marks_order_paid()
    {
        var (show, seat) = await SeedAsync();
        var owner = CustomerId.New();
        var held = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, owner, Guid.NewGuid()), CancellationToken.None);
        Assert.True(held.IsSuccess, held.Error?.Message);
        var service = new BookingService(Store, new SimulatedPaymentGateway());
        var key = Guid.NewGuid().ToString();
        var paid = await service.PayAsync(held.Value.OrderId, owner.Value, key, CancellationToken.None);
        Assert.True(paid.IsSuccess, paid.Error?.Message);
        var replay = await service.PayAsync(held.Value.OrderId, owner.Value, key, CancellationToken.None);
        Assert.Equivalent(paid.Value, replay.Value, strict: true);
        await using var db = fixture.CreateContext();
        Assert.Equal(OrderStatus.Paid, (await db.Orders.SingleAsync(x => x.Id == new OrderId(held.Value.OrderId), CancellationToken.None)).Status);
        Assert.Equal(HoldStatus.Consumed, (await db.Holds.SingleAsync(x => x.Id == new HoldId(held.Value.HoldId), CancellationToken.None)).Status);
        Assert.Equal(new OrderId(held.Value.OrderId), (await db.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None)).SoldOrderId);
    }

    [Fact]
    public async Task Another_customer_cannot_read_or_pay_an_order_by_guessing_its_id()
    {
        var (show, seat) = await SeedAsync();
        var held = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), CancellationToken.None);
        var stranger = CustomerId.New();
        var read = await Store.GetOrderAsync(new OrderId(held.Value.OrderId), stranger, CancellationToken.None);
        var pay = await Store.BeginPaymentAsync(new OrderId(held.Value.OrderId), stranger, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal("order.not_found", read.Error?.Code);
        Assert.Equal("order.not_found", pay.Error?.Code);
    }

    [Fact]
    public async Task A_late_provider_result_cannot_sell_inventory_reheld_by_someone_else()
    {
        var (show, seat) = await SeedAsync();
        var owner = CustomerId.New();
        var first = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, owner, Guid.NewGuid()), CancellationToken.None);
        clock.Advance(Hold.Duration);
        var next = await Store.HoldAsync(new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), CancellationToken.None);
        Assert.True(next.IsSuccess, next.Error?.Message);
        var late = await Store.CompletePaymentAsync(new OrderId(first.Value.OrderId), owner, "sim-late", CancellationToken.None);
        Assert.False(late.IsSuccess);
        await using var db = fixture.CreateContext();
        var inventory = await db.Seats.SingleAsync(x => x.Id == seat.Id, CancellationToken.None);
        Assert.Equal(new HoldId(next.Value.HoldId), inventory.ActiveHoldId);
        Assert.Null(inventory.SoldOrderId);
    }

    [Theory]
    [InlineData(ReservationMode.Pessimistic)]
    [InlineData(ReservationMode.Optimistic)]
    [InlineData(ReservationMode.RedisTtl)]
    public async Task Hundreds_of_parallel_reservations_have_exactly_one_winner_and_no_orphan_orders(ReservationMode mode)
    {
        var (show, seat) = await SeedAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var store = new SqlBookingStore(new ContextFactory(fixture), clock, mode, new RedisSeatLeases(fixture.Redis));
        var contenders = Enumerable.Range(0, 256).Select(_ => store.HoldAsync(
            new HoldCommand(show.Id, seat.Id, CustomerId.New(), Guid.NewGuid()), timeout.Token));
        var results = await Task.WhenAll(contenders);
        var winner = Assert.Single(results, result => result.IsSuccess);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Orders.CountAsync(x => x.SeatId == seat.Id, timeout.Token));
        Assert.Equal(1, await db.Holds.CountAsync(x => x.SeatId == seat.Id, timeout.Token));
        Assert.Equal(new HoldId(winner.Value.HoldId), (await db.Seats.SingleAsync(x => x.Id == seat.Id, timeout.Token)).ActiveHoldId);
    }

    [Fact]
    public async Task A_stale_redis_owner_cannot_release_a_new_owners_hold()
    {
        var leases = new RedisSeatLeases(fixture.Redis);
        var seat = SeatId.New();
        var first = HoldId.New();
        var next = HoldId.New();
        Assert.True(await leases.AcquireAsync(seat, first, Hold.Duration, CancellationToken.None));
        await leases.ReleaseAsync(seat, first, CancellationToken.None);
        Assert.True(await leases.AcquireAsync(seat, next, Hold.Duration, CancellationToken.None));
        await leases.ReleaseAsync(seat, first, CancellationToken.None);
        Assert.False(await leases.AcquireAsync(seat, HoldId.New(), Hold.Duration, CancellationToken.None));
    }

    [Fact]
    public async Task Redis_holds_expire_without_a_cleanup_worker()
    {
        var leases = new RedisSeatLeases(fixture.Redis);
        var seat = SeatId.New();
        Assert.True(await leases.AcquireAsync(seat, HoldId.New(), TimeSpan.FromMilliseconds(100), CancellationToken.None));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!await leases.AcquireAsync(seat, HoldId.New(), Hold.Duration, timeout.Token))
            await Task.Delay(TimeSpan.FromMilliseconds(25), timeout.Token);
    }

    private async Task<(Event Show, Seat Seat)> SeedAsync()
    {
        var now = clock.GetUtcNow();
        var show = Event.Schedule(CustomerId.New(), "show-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seat = Seat.Create(show.Id, "B-14", "Stalls", Money.Create(32.5m, "JOD").Value).Value;
        Assert.True(show.Publish(1, now).IsSuccess);
        await using var db = fixture.CreateContext();
        db.AddRange(show, seat);
        await db.SaveChangesAsync(CancellationToken.None);
        return (show, seat);
    }

    private sealed class ContextFactory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
