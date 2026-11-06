using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Cancellations;
using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.IntegrationTests;

public sealed partial class CancellationTests
{
    private SqlEventCancellationStore Events => new(Contexts, clock);
    [Fact]
    public async Task Event_cancellation_refunds_only_remaining_seats_and_survives_permission_revocation()
    {
        var d = await Seed(); var gateway = new Gateway();
        Assert.True((await Store.RequestSeatAsync(d.Customer.Id, d.Order.Value, d.Seats[0].Id.Value, Guid.NewGuid(), "One guest cancelled", Ct)).IsSuccess);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[0].Id, Ct);
        var prior = gateway.SeatRefunds.Keys.Single(); var key = Guid.NewGuid();
        var preview = (await Events.GetAsync(d.Manager.Id, d.Show.Id.Value, 0, Ct)).Value;
        Assert.True(preview.CanCancel); Assert.Equal(35, preview.Totals.Single().RemainingAmount);
        var result = await Events.CancelAsync(d.Manager.Id, d.Show.Id.Value, key, "The entire event is cancelled", Ct);
        Assert.True(result.IsSuccess, result.Error?.Message); Assert.Equal("Processing", result.Value.Status);
        Assert.True((await Events.CancelAsync(d.Manager.Id, d.Show.Id.Value, key, "The entire event is cancelled", Ct)).IsSuccess);
        Assert.Equal("event.conflict", (await Events.CancelAsync(d.Manager.Id, d.Show.Id.Value, key, "Different cancellation reason", Ct)).Error?.Code);
        Assert.False((await Gate.AdmitAsync(d.Inspector.Id, d.Qr, Guid.NewGuid(), Ct)).IsSuccess);
        Assert.False((await Booking().HoldAsync(new(d.Show.Id, d.Seats[0].Id, CustomerId.New(), Guid.NewGuid()), Ct)).IsSuccess);
        var experience = new SqlExperienceStore(Contexts, Settings, clock);
        Assert.Empty(await experience.TicketsAsync(d.Customer.Id, Ct)); Assert.Null(await experience.ReadyTicketAsync(d.Order.Value, d.Customer.Id, Ct));
        Assert.True((await Store.GetAsync(d.Customer.Id, d.Order.Value, Ct)).Value.EventCancelled);
        Assert.Equal("order.not_found", (await Store.RequestAsync(d.Inspector.Id, d.Order.Value, Guid.NewGuid(), "Unassigned after event closure", Ct)).Error?.Code);
        Assert.Equal("order.not_found", (await Store.RequestSeatAsync(d.Inspector.Id, d.Order.Value, d.Seats[1].Id.Value, Guid.NewGuid(), "Unassigned after event closure", Ct)).Error?.Code);
        await using (var db = fixture.CreateContext())
        { var manager = await db.Set<UserRecord>().SingleAsync(x => x.Id == d.Manager.Id); manager.CanManageVenues = false; await db.SaveChangesAsync(); }
        Assert.False((await Events.GetAsync(d.Manager.Id, d.Show.Id.Value, 0, Ct)).IsSuccess);
        await Task.WhenAll(Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct), Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct));
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[1].Id, Ct);
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct);
        Assert.Equal(2, gateway.SeatRefunds.Count); Assert.Contains(prior, gateway.SeatRefunds.Keys); Assert.Equal(70, gateway.SeatRefunds.Values.Sum(x => x.Amount)); Assert.Empty(gateway.Refunded);
        var completed = (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value;
        Assert.Equal("Completed", completed.Status); Assert.Equal(0, completed.Totals.Single().RemainingAmount); Assert.Equal(1, completed.CompletedBookings);
        await using var check = fixture.CreateContext(); Assert.False(await check.Seats.AnyAsync(x => x.SoldOrderId == d.Order));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Event_cancellation_reuses_full_refunds_and_closes_unpaid_orders(bool paid)
    {
        var d = await Seed(paid); var gateway = new Gateway();
        if (paid) Assert.True((await Store.RequestAsync(d.Customer.Id, d.Order.Value, Guid.NewGuid(), "Original full refund", Ct)).IsSuccess);
        Assert.True((await Events.CancelAsync(d.Organizer.Id, d.Show.Id.Value, Guid.NewGuid(), "Event cannot go ahead", Ct)).IsSuccess);
        Assert.False((await Booking().CompletePaymentAsync(d.Order, new(d.Customer.Id), "late-payment", Ct)).IsSuccess);
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct);
        await Processor(gateway).ProcessAsync(d.Order, Ct);
        await using var db = fixture.CreateContext();
        Assert.False(await db.Set<SeatCancellationRecord>().AnyAsync(x => x.OrderId == d.Order));
        Assert.Equal(1, await db.Set<CancellationRecord>().CountAsync(x => x.OrderId == d.Order));
        Assert.Equal(paid ? 1 : 0, gateway.Calls);
        Assert.Equal("Completed", (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value.Status);
        Assert.Equal(OrderStatus.Cancelled, (await db.Orders.SingleAsync(x => x.Id == d.Order)).Status);
        Assert.False(await db.Seats.AnyAsync(x => x.EventId == d.Show.Id && (x.SoldOrderId != null || x.ActiveHoldId != null)));
    }
    [Fact]
    public async Task Event_cancellation_rejects_unassigned_roles_started_events_and_any_admission()
    {
        var d = await Seed();
        foreach (var actor in new[] { d.Customer.Id, d.Inspector.Id, Guid.NewGuid() })
            Assert.Equal("event.not_found", (await Events.CancelAsync(actor, d.Show.Id.Value, Guid.NewGuid(), "No permission here", Ct)).Error?.Code);
        Assert.True((await Gate.AdmitAsync(d.Inspector.Id, d.Qr, Guid.NewGuid(), Ct)).IsSuccess);
        Assert.Equal("admitted", (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value.BlockedReason);
        Assert.Equal("event.admitted", (await Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, Guid.NewGuid(), "Cannot cancel admitted event", Ct)).Error?.Code);
        var other = await Seed(); clock.Now = other.Show.StartsAt;
        Assert.Equal("event.closed", (await Events.CancelAsync(other.Admin.Id, other.Show.Id.Value, Guid.NewGuid(), "Cannot cancel started event", Ct)).Error?.Code);
    }
    [Fact]
    public async Task Event_cancellation_serializes_with_admission_and_payment()
    {
        for (var i = 0; i < 3; i++)
        {
            var d = await Seed();
            var cancel = Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, Guid.NewGuid(), "Event cancellation race", Ct);
            var admit = Gate.AdmitAsync(d.Inspector.Id, d.Qr, Guid.NewGuid(), Ct);
            await Task.WhenAll(cancel, admit); Assert.NotEqual((await cancel).IsSuccess, (await admit).IsSuccess);
        }
        var unpaid = await Seed(false);
        var closing = Events.CancelAsync(unpaid.Admin.Id, unpaid.Show.Id.Value, Guid.NewGuid(), "Close during checkout", Ct);
        var payment = Booking().CompletePaymentAsync(unpaid.Order, new(unpaid.Customer.Id), "sim-race", Ct);
        await Task.WhenAll(closing, payment); Assert.True((await closing).IsSuccess);
        await Processor(new Gateway()).PrepareEventOrderAsync(unpaid.Show.Id, unpaid.Order, Ct);
        Assert.Equal((await payment).IsSuccess, (await Booking().CompletePaymentAsync(unpaid.Order, new(unpaid.Customer.Id), "sim-race", Ct)).IsSuccess);
    }
    [Fact]
    public async Task Event_refund_monitor_reports_retry_and_recovers_with_the_same_provider_identity()
    {
        var d = await Seed(); var gateway = new Gateway { LoseFirstAcknowledgement = true };
        Assert.True((await Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, Guid.NewGuid(), "Event is cancelled", Ct)).IsSuccess);
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[0].Id, Ct);
        clock.Now = clock.Now.AddMinutes(2);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[0].Id, Ct);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[1].Id, Ct);
        Assert.Equal(3, gateway.Calls); Assert.Equal(2, gateway.SeatRefunds.Count);
        Assert.Equal("Completed", (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value.Status);
        Assert.Empty((await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 100, Ct)).Value.Bookings);
    }
    [Fact]
    public async Task Event_monitor_separates_currencies_and_replays_committed_payment_without_compensation()
    {
        var d = await Seed();
        var seat = TicketFlow.Domain.Booking.Seat.Create(d.Show.Id, "B01", "Balcony", Money.Create(12, "USD").Value).Value;
        await using (var db = fixture.CreateContext()) { db.Add(seat); await db.SaveChangesAsync(); }
        var held = await Booking().HoldAsync(new(d.Show.Id, seat.Id, new(d.Customer.Id), Guid.NewGuid()), Ct);
        Assert.True(held.IsSuccess);
        var otherId = new OrderId(held.Value.OrderId);
        Assert.True((await Booking().CompletePaymentAsync(otherId, new(d.Customer.Id), "sim-usd", Ct)).IsSuccess);
        var accepted = await Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, Guid.NewGuid(), "Cancel both currency bookings", Ct);
        Assert.True(accepted.IsSuccess); Assert.Equal(2, accepted.Value.Totals.Count);
        Assert.Equal(70, accepted.Value.Totals.Single(x => x.Currency == "JOD").RemainingAmount);
        Assert.Equal(12, accepted.Value.Totals.Single(x => x.Currency == "USD").RemainingAmount);
        var gateway = new Gateway();
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct);
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, otherId, Ct);
        foreach (var line in d.Seats) await Processor(gateway).ProcessSeatAsync(d.Order, line.Id, Ct);
        await Processor(gateway).ProcessSeatAsync(otherId, seat.Id, Ct);
        Assert.True((await Booking().CompletePaymentAsync(otherId, new(d.Customer.Id), "sim-usd", Ct)).IsSuccess);
        Assert.False((await Booking().BeginPaymentAsync(otherId, new(d.Customer.Id), Guid.NewGuid(), Ct)).IsSuccess);
        Assert.Equal("Completed", (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value.Status);
    }
    [Fact]
    public async Task Event_without_orders_completes_immediately_and_request_key_cannot_cancel_two_events()
    {
        var d = await Seed();
        var empty = TicketFlow.Domain.Events.Event.Schedule(new(d.Organizer.Id), "empty-" + Guid.NewGuid().ToString("N"), "Empty event", "Amman", clock.Now.AddDays(20), clock.Now).Value;
        empty.Publish(1, clock.Now);
        await using (var db = fixture.CreateContext())
        { db.Add(empty); db.Add(TicketFlow.Domain.Booking.Seat.Create(empty.Id, "A01", "Stalls", Money.Create(35, "JOD").Value).Value); await db.SaveChangesAsync(); }
        var key = Guid.NewGuid();
        var results = await Task.WhenAll(Events.CancelAsync(d.Admin.Id, empty.Id.Value, key, "No event will proceed", Ct), Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, key, "No event will proceed", Ct));
        Assert.Single(results, x => x.IsSuccess); Assert.Single(results, x => x.Error?.Code == "event.conflict");
        var result = await Events.CancelAsync(d.Admin.Id, empty.Id.Value, Guid.NewGuid(), "No event will proceed", Ct);
        Assert.True(result.IsSuccess); Assert.Equal("Completed", result.Value.Status); Assert.Equal(0, result.Value.TotalBookings);
    }

    [Fact]
    public async Task Zero_price_seat_still_requires_refund_completion_and_inventory_release()
    {
        var d = await Seed(otherAmount: 0); var gateway = new Gateway();
        Assert.True((await Store.RequestSeatAsync(d.Customer.Id, d.Order.Value, d.Seats[0].Id.Value, Guid.NewGuid(), "Paid guest cancelled", Ct)).IsSuccess);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[0].Id, Ct);
        Assert.True((await Events.CancelAsync(d.Admin.Id, d.Show.Id.Value, Guid.NewGuid(), "Close event including free seat", Ct)).IsSuccess);
        await Processor(gateway).PrepareEventOrderAsync(d.Show.Id, d.Order, Ct);
        var pending = (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value;
        Assert.Equal(0, pending.Totals.Single().RemainingAmount); Assert.Equal("Processing", pending.Status);
        await Processor(gateway).ProcessSeatAsync(d.Order, d.Seats[1].Id, Ct);
        Assert.Equal("Completed", (await Events.GetAsync(d.Admin.Id, d.Show.Id.Value, 0, Ct)).Value.Status);
    }

}
