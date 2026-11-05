using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TicketFlow.Application.Admission;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Cancellations;
using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;
namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class CancellationTests(SqlServerFixture fixture)
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly JwtSettings Settings = new("test", "test", new byte[64]);
    private readonly TestClock clock = new(DateTimeOffset.UtcNow);
    private Factory Contexts => new(fixture);
    private SqlCancellationStore Store => new(Contexts, clock);
    private SqlAdmissionStore Gate => new(Contexts, Settings, clock);
    private SqlBookingStore Booking(ReservationMode mode = ReservationMode.Pessimistic) => new(Contexts, clock, mode, new RedisSeatLeases(fixture.Redis));
    private RefundProcessor Processor(IPaymentGateway gateway) => new(Contexts, gateway, clock, NullLogger<RefundProcessor>.Instance, new RedisSeatLeases(fixture.Redis));

    [Theory]
    [InlineData(ReservationMode.Pessimistic)]
    [InlineData(ReservationMode.Optimistic)]
    [InlineData(ReservationMode.RedisTtl)]
    public async Task Unpaid_group_cancellation_releases_all_seats_and_owned_redis_tokens_without_a_refund(ReservationMode mode)
    {
        var data = await Seed(false, mode); var key = Guid.NewGuid(); var gateway = new Gateway();
        var result = await Store.RequestAsync(data.Customer.Id, data.Order.Value, key, "Changed plans", Ct);
        Assert.True(result.IsSuccess, result.Error?.Message); Assert.Equal("Cancelled", result.Value.Status);
        Assert.Equal(0, result.Value.Cancellation!.RefundAmount);
        await Processor(gateway).ProcessAsync(data.Order, Ct); Assert.Equal(0, gateway.Calls);
        var replacement = await Booking(mode).HoldAsync(new(data.Show.Id, data.Seats[0].Id, CustomerId.New(), Guid.NewGuid(), data.Seats.Select(s => s.Id).ToArray()), Ct);
        Assert.True(replacement.IsSuccess, replacement.Error?.Message);
        Assert.True((await Store.RequestAsync(data.Customer.Id, data.Order.Value, key, "Changed plans", Ct)).IsSuccess);
        await Processor(gateway).ProcessAsync(data.Order, Ct);
        await using var db = fixture.CreateContext();
        Assert.Equal(2, await db.Seats.CountAsync(s => s.EventId == data.Show.Id && s.ActiveHoldId != null));
        Assert.Equal(1, await db.Set<CancellationRecord>().CountAsync(c => c.OrderId == data.Order));
        Assert.Equal("cancellation.conflict", (await Store.RequestAsync(data.Customer.Id, data.Order.Value, key, "Different reason", Ct)).Error?.Code);
        Assert.False((await Booking().CompletePaymentAsync(data.Order, new(data.Customer.Id), "late-payment", Ct)).IsSuccess);
    }
    [Fact]
    public async Task Ambiguous_refund_failure_recovers_after_restart_without_double_refund_or_early_release()
    {
        var data = await Seed(true, ReservationMode.RedisTtl); var gateway = new Gateway { LoseFirstAcknowledgement = true };
        var accepted = await Store.RequestAsync(data.Customer.Id, data.Order.Value, Guid.NewGuid(), "Changed plans", Ct);
        Assert.True(accepted.IsSuccess, accepted.Error?.Message); Assert.Equal("RefundPending", accepted.Value.Status);
        Assert.False((await Gate.AdmitAsync(data.Inspector.Id, data.Qr, Guid.NewGuid(), Ct)).IsSuccess);
        await Processor(gateway).ProcessAsync(data.Order, Ct);
        await using (var db = fixture.CreateContext())
        {
            Assert.Equal(OrderStatus.RefundPending, (await db.Orders.SingleAsync(o => o.Id == data.Order)).Status);
            Assert.Equal(2, await db.Seats.CountAsync(s => s.SoldOrderId == data.Order));
            Assert.Null((await db.Set<CancellationRecord>().SingleAsync(c => c.OrderId == data.Order)).CompletedAt);
        }
        clock.Now = clock.Now.AddMinutes(2);
        await Task.WhenAll(Processor(gateway).ProcessAsync(data.Order, Ct), Processor(gateway).ProcessAsync(data.Order, Ct));
        var recovered = (await Store.GetAsync(data.Customer.Id, data.Order.Value, Ct)).Value;
        Assert.Equal("Refunded", recovered.Cancellation!.Status); Assert.Equal(70, recovered.Cancellation.RefundAmount);
        Assert.Equal(2, gateway.Calls); Assert.Single(gateway.Refunded);
        await using (var db = fixture.CreateContext())
        {
            Assert.Equal(0, await db.Seats.CountAsync(s => s.SoldOrderId == data.Order));
            Assert.Equal(1, await db.Set<CancellationRecord>().CountAsync(c => c.OrderId == data.Order));
            Assert.False(await db.Set<SeatAdmissionRecord>().AnyAsync(a => a.OrderId == data.Order));
        }
        var again = await Store.RequestAsync(data.Admin.Id, data.Order.Value, Guid.NewGuid(), "Operator retry", Ct);
        Assert.Equal("Refunded", again.Value.Cancellation!.Status); await Processor(gateway).ProcessAsync(data.Order, Ct); Assert.Equal(2, gateway.Calls);
        var replacement = await Booking(ReservationMode.RedisTtl).HoldAsync(new(data.Show.Id, data.Seats[0].Id, CustomerId.New(), Guid.NewGuid(), data.Seats.Select(s => s.Id).ToArray()), Ct);
        Assert.True(replacement.IsSuccess, replacement.Error?.Message);
    }
    [Fact]
    public async Task Admission_and_cancellation_are_mutually_exclusive_under_concurrent_requests()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var data = await Seed();
            var cancel = Store.RequestAsync(data.Customer.Id, data.Order.Value, Guid.NewGuid(), "Changed plans", Ct);
            var admit = Gate.AdmitAsync(data.Inspector.Id, data.Qr, Guid.NewGuid(), Ct);
            await Task.WhenAll(cancel, admit);
            Assert.NotEqual((await cancel).IsSuccess, (await admit).IsSuccess);
            await using var db = fixture.CreateContext();
            if ((await admit).IsSuccess)
            {
                Assert.Equal("Admitted", (await admit).Value.Status); Assert.Equal("cancellation.admitted", (await cancel).Error?.Code);
                Assert.Equal("cancellation.admitted", (await Store.RequestAsync(data.Admin.Id, data.Order.Value, Guid.NewGuid(), "Admin override attempt", Ct)).Error?.Code);
                Assert.Equal(2, await db.Seats.CountAsync(s => s.SoldOrderId == data.Order));
                Assert.False(await db.Set<CancellationRecord>().AnyAsync(c => c.OrderId == data.Order));
            }
            else
            {
                await Processor(new Gateway()).ProcessAsync(data.Order, Ct);
                Assert.False(await db.Set<SeatAdmissionRecord>().AnyAsync(a => a.OrderId == data.Order));
                Assert.Equal(0, await db.Seats.CountAsync(s => s.SoldOrderId == data.Order));
            }
        }
    }
    [Fact]
    public async Task Current_scope_and_roles_apply_and_customers_cannot_cancel_after_start()
    {
        var data = await Seed();
        foreach (var actor in new[] { Guid.NewGuid(), data.Inspector.Id })
        {
            Assert.False((await Store.GetAsync(actor, data.Order.Value, Ct)).IsSuccess);
            Assert.Equal("order.not_found", (await Store.RequestAsync(actor, data.Order.Value, Guid.NewGuid(), "Not authorized", Ct)).Error?.Code);
        }
        Assert.True((await Store.GetAsync(data.Manager.Id, data.Order.Value, Ct)).Value.CanCancel);
        Assert.True((await Store.GetAsync(data.Organizer.Id, data.Order.Value, Ct)).Value.CanCancel);
        await using (var db = fixture.CreateContext())
        {
            db.Remove(await db.Set<VenueMembership>().SingleAsync(m => m.UserId == data.Manager.Id));
            var organizer = await db.Set<UserRecord>().SingleAsync(u => u.Id == data.Organizer.Id); organizer.Role = "Customer";
            await db.SaveChangesAsync();
        }
        Assert.False((await Store.RequestAsync(data.Manager.Id, data.Order.Value, Guid.NewGuid(), "Revoked manager", Ct)).IsSuccess);
        Assert.False((await Store.RequestAsync(data.Organizer.Id, data.Order.Value, Guid.NewGuid(), "Revoked organizer", Ct)).IsSuccess);
        clock.Now = data.Show.StartsAt.AddMinutes(1);
        Assert.Equal("event_started", (await Store.GetAsync(data.Customer.Id, data.Order.Value, Ct)).Value.BlockedReason);
        Assert.Equal("cancellation.forbidden", (await Store.RequestAsync(data.Customer.Id, data.Order.Value, Guid.NewGuid(), "Late customer", Ct)).Error?.Code);
        Assert.True((await Store.RequestAsync(data.Admin.Id, data.Order.Value, Guid.NewGuid(), "Customer did not arrive", Ct)).IsSuccess);
    }
    [Fact]
    public async Task Assigned_organizer_and_venue_manager_can_cancel_but_not_in_another_venue()
    {
        var first = await Seed(); var second = await Seed();
        Assert.False((await Store.RequestAsync(first.Manager.Id, second.Order.Value, Guid.NewGuid(), "Wrong venue", Ct)).IsSuccess);
        Assert.False((await Store.RequestAsync(first.Organizer.Id, second.Order.Value, Guid.NewGuid(), "Wrong organizer", Ct)).IsSuccess);
        Assert.True((await Store.RequestAsync(first.Manager.Id, first.Order.Value, Guid.NewGuid(), "Managed cancellation", Ct)).IsSuccess);
        Assert.True((await Store.RequestAsync(second.Organizer.Id, second.Order.Value, Guid.NewGuid(), "Organized cancellation", Ct)).IsSuccess);
    }
    [Fact]
    public async Task Concurrent_payment_cannot_sell_a_cancelled_group_and_stale_paid_projections_do_not_restore_access()
    {
        var data = await Seed(false);
        var cancel = Store.RequestAsync(data.Customer.Id, data.Order.Value, Guid.NewGuid(), "Changed plans", Ct);
        var payment = Booking().CompletePaymentAsync(data.Order, new(data.Customer.Id), "sim-" + data.Order, Ct);
        await Task.WhenAll(cancel, payment); Assert.True((await cancel).IsSuccess, (await cancel).Error?.Message);
        await Processor(new Gateway()).ProcessAsync(data.Order, Ct);
        await using var db = fixture.CreateContext();
        Assert.Equal(OrderStatus.Cancelled, (await db.Orders.SingleAsync(o => o.Id == data.Order)).Status);
        Assert.Equal(0, await db.Seats.CountAsync(s => s.SoldOrderId == data.Order || (s.EventId == data.Show.Id && s.ActiveHoldId != null)));
        var paid = new OrderPaidV1(data.Order.Value, data.Show.Id.Value, data.Seats[0].Id.Value, data.Customer.Id, 70, "JOD", clock.Now);
        var body = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(paid);
        foreach (var consumer in new[] { "tickets", "notifications", "analytics" })
            await new ProjectionConsumer(Contexts, clock).HandleAsync(consumer, Guid.NewGuid(), EventKinds.OrderPaid, body, null, Ct);
        var experience = new SqlExperienceStore(Contexts, Settings, clock);
        Assert.Null(await experience.ReadyTicketAsync(data.Order.Value, data.Customer.Id, Ct));
        Assert.Empty(await experience.TicketsAsync(data.Customer.Id, Ct));
        Assert.Empty((await experience.DashboardAsync(data.Organizer.Id, Ct)).Revenue);
        Assert.Contains("cancelled", Assert.Single(await experience.NotificationsAsync(data.Customer.Id, Ct)).Message);
        Assert.False((await Gate.AdmitAsync(data.Inspector.Id, data.Qr, Guid.NewGuid(), Ct)).IsSuccess);
    }
    [Fact]
    public async Task Invalid_reason_or_key_does_not_create_a_cancellation_and_key_cannot_target_another_order()
    {
        var first = await Seed();
        Assert.Equal("cancellation.validation", (await Store.RequestAsync(first.Customer.Id, first.Order.Value, Guid.Empty, "Changed plans", Ct)).Error?.Code);
        Assert.False((await Store.RequestAsync(first.Customer.Id, first.Order.Value, Guid.NewGuid(), " ", Ct)).IsSuccess);
        var second = await Seed(); var key = Guid.NewGuid();
        Assert.True((await Store.RequestAsync(first.Admin.Id, first.Order.Value, key, "Changed plans", Ct)).IsSuccess);
        Assert.Equal("cancellation.conflict", (await Store.RequestAsync(first.Admin.Id, second.Order.Value, key, "Changed plans", Ct)).Error?.Code);
    }
    private async Task<Data> Seed(bool paid = true, ReservationMode mode = ReservationMode.Pessimistic)
    {
        var users = new[] { "Customer", "Inspector", "Organizer", "VenueManager", "Administrator" }.Select(role => new UserRecord
        { Id = Guid.NewGuid(), Email = Guid.NewGuid() + "@EXAMPLE.TEST", DisplayName = role, PasswordHash = "test-only", Role = role == "VenueManager" || role == "Administrator" ? "Customer" : role, CanManageVenues = role == "VenueManager", IsAdministrator = role == "Administrator" }).ToArray();
        var show = Event.Schedule(new(users[2].Id), "cancel-" + Guid.NewGuid().ToString("N"), "Cancellation show", "Amman", clock.Now.AddDays(10), clock.Now).Value;
        var seats = new[] { "A01", "A02" }.Select(label => Seat.Create(show.Id, label, "Stalls", Money.Create(35, "JOD").Value).Value).ToArray(); show.Publish(2, clock.Now);
        var venue = new VenueRecord { Id = Guid.NewGuid(), Name = "Cancellation " + Guid.NewGuid(), Address = "Amman" };
        var hall = new HallRecord { Id = Guid.NewGuid(), VenueId = venue.Id, Name = "Main", Rows = 1, Columns = 2, Tier = "Stalls" };
        await using var db = fixture.CreateContext(); db.AddRange(users); db.Add(show); db.AddRange(seats); db.Add(venue); db.Add(hall);
        db.Add(new HallBooking { EventId = show.Id.Value, HallId = hall.Id, HallRevision = 1, StartsAt = show.StartsAt, EndsAt = show.StartsAt.AddHours(2) });
        foreach (var (index, permission) in new[] { (1, "Inspector"), (2, "Organizer"), (3, "Manager") }) db.Add(new VenueMembership { VenueId = venue.Id, UserId = users[index].Id, Permission = permission });
        await db.SaveChangesAsync();
        var held = await Booking(mode).HoldAsync(new(show.Id, seats[0].Id, new(users[0].Id), Guid.NewGuid(), seats.Select(s => s.Id).ToArray()), Ct);
        Assert.True(held.IsSuccess, held.Error?.Message); var id = new OrderId(held.Value.OrderId);
        if (paid)
        {
            Assert.True((await Booking(mode).CompletePaymentAsync(id, new(users[0].Id), "sim-" + id, Ct)).IsSuccess);
            var message = await db.Set<OutboxMessage>().SingleAsync(x => x.Kind == EventKinds.OrderPaid && x.Payload.Contains(id.Value.ToString()));
            await new ProjectionConsumer(Contexts, clock).HandleAsync("tickets", message.Id, message.Kind, System.Text.Encoding.UTF8.GetBytes(message.Payload), null, Ct);
        }
        return new(show, seats, id, users[0], users[1], users[2], users[3], users[4], new(show.Id.Value, TicketCode.CreateSeat(Settings, id.Value, users[0].Id, seats[0].Id.Value)));
    }
    private sealed record Data(Event Show, Seat[] Seats, OrderId Order, UserRecord Customer, UserRecord Inspector, UserRecord Organizer, UserRecord Manager, UserRecord Admin, GateRequest Qr);
    private sealed class TestClock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now { get; set; } = now; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Gateway : IPaymentGateway
    {
        public bool LoseFirstAcknowledgement { get; init; }
        public int Calls { get; private set; }
        public HashSet<OrderId> Refunded { get; } = [];
        public Task<Result<PaymentReceipt>> ChargeAsync(OrderId id, Money total, CancellationToken ct) => throw new NotSupportedException();
        public Task RefundAsync(OrderId id, PaymentReceipt receipt, CancellationToken ct)
        { Calls++; Refunded.Add(id); if (LoseFirstAcknowledgement && Calls == 1) throw new TimeoutException("Acknowledgement lost after provider refund"); return Task.CompletedTask; }
    }
    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
        public Task<TicketFlowDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
    }
}
