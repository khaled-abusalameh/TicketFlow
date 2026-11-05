using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Admission;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Admission;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class AdmissionTests(SqlServerFixture fixture)
{
    private static readonly JwtSettings Settings = new("test", "test", new byte[64]);
    private SqlAdmissionStore Store() => new(new Factory(fixture), Settings, TimeProvider.System);
    [Fact]
    public async Task Concurrent_devices_record_one_group_entry_and_retry_does_not_admit_twice()
    {
        var data = await Seed();
        var firstKey = Guid.NewGuid(); var secondKey = Guid.NewGuid();
        Assert.Equal("Ready", (await Store().InspectAsync(data.Actor, data.Request, CancellationToken.None)).Value.Status);
        var results = await Task.WhenAll(Store().AdmitAsync(data.Actor, data.Request, firstKey, CancellationToken.None), Store().AdmitAsync(data.OtherActor, data.Request, secondKey, CancellationToken.None));
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error?.Message));
        Assert.Single(results, r => r.Value.Status == "Admitted");
        Assert.Single(results, r => r.Value.Status == "AlreadyUsed");
        var winner = results[0].Value.Status == "Admitted" ? data.Actor : data.OtherActor;
        var key = winner == data.Actor ? firstKey : secondKey;
        var replay = await Store().AdmitAsync(winner, data.Request, key, CancellationToken.None);
        Assert.Equal("Replay", replay.Value.Status);
        Assert.Equal("AlreadyUsed", (await Store().AdmitAsync(winner, data.Request, Guid.NewGuid(), CancellationToken.None)).Value.Status);
        Assert.Equal("AlreadyUsed", (await Store().InspectAsync(data.Actor, data.Request, CancellationToken.None)).Value.Status);
        var history = await Store().HistoryAsync(data.Actor, data.Request.EventId, CancellationToken.None);
        var entry = Assert.Single(history.Value); Assert.Equal(2, entry.Seats.Count); Assert.NotEqual(default, entry.AdmittedAt);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Set<AdmissionRecord>().CountAsync(x => x.OrderId == new OrderId(data.Order)));
    }
    [Fact]
    public async Task Wrong_event_tampering_unpaid_and_unready_tickets_do_not_record_entry()
    {
        var data = await Seed();
        var other = await Seed();
        var pending = await Seed(false);
        Assert.Equal("ticket.not_found", (await Store().AdmitAsync(pending.Actor, pending.Request, Guid.NewGuid(), CancellationToken.None)).Error?.Code);
        Assert.False((await Store().AdmitAsync(data.Actor, data.Request with { EventId = other.Request.EventId }, Guid.NewGuid(), CancellationToken.None)).IsSuccess);
        Assert.Equal("ticket.not_found", (await Store().AdmitAsync(data.Actor, data.Request with { Code = data.Request.Code[..^1] + (data.Request.Code[^1] == 'A' ? 'B' : 'A') }, Guid.NewGuid(), CancellationToken.None)).Error?.Code);
        Assert.False((await Store().InspectAsync(data.Actor, data.Request with { Code = "not-a-ticket" }, CancellationToken.None)).IsSuccess);
        Assert.Equal("gate.validation", (await Store().AdmitAsync(data.Actor, data.Request, Guid.Empty, CancellationToken.None)).Error?.Code);
        await using var db = fixture.CreateContext();
        var doc = await db.Set<TicketDocument>().SingleAsync(x => x.OrderId == data.Order);
        db.Remove(doc); await db.SaveChangesAsync();
        Assert.Equal("ticket.not_found", (await Store().AdmitAsync(data.Actor, data.Request, Guid.NewGuid(), CancellationToken.None)).Error?.Code);
        Assert.False(await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == new OrderId(data.Order)));
    }
    [Fact]
    public async Task Revoked_assignment_or_global_role_blocks_stale_preview_and_history()
    {
        var data = await Seed();
        var store = Store();
        Assert.Contains((await store.EventsAsync(data.Actor, CancellationToken.None)).Value, x => x.Id == data.Request.EventId);
        Assert.Equal("Ready", (await store.InspectAsync(data.Actor, data.Request, CancellationToken.None)).Value.Status);
        await using var db = fixture.CreateContext();
        db.Remove(await db.Set<VenueMembership>().SingleAsync(x => x.UserId == data.Actor)); await db.SaveChangesAsync();
        Assert.Equal("gate.forbidden", (await store.AdmitAsync(data.Actor, data.Request, Guid.NewGuid(), CancellationToken.None)).Error?.Code);
        Assert.False((await store.HistoryAsync(data.Actor, data.Request.EventId, CancellationToken.None)).IsSuccess);
        var second = await db.Set<UserRecord>().SingleAsync(x => x.Id == data.OtherActor); second.Role = "Customer"; await db.SaveChangesAsync();
        Assert.False((await store.AdmitAsync(data.OtherActor, data.Request, Guid.NewGuid(), CancellationToken.None)).IsSuccess);
        Assert.False((await store.EventsAsync(data.OtherActor, CancellationToken.None)).IsSuccess);
        Assert.False(await db.Set<AdmissionRecord>().AnyAsync(x => x.OrderId == new OrderId(data.Order)));
    }
    private async Task<(Guid Actor, Guid OtherActor, Guid Order, GateRequest Request)> Seed(bool complete = true)
    {
        var now = DateTimeOffset.UtcNow; var factory = new Factory(fixture);
        var show = Event.Schedule(CustomerId.New(), "gate-" + Guid.NewGuid().ToString("N"), "Gate show", "Amman", now.AddDays(10), now).Value;
        var seats = new[] { "A01", "A02" }.Select(label => Seat.Create(show.Id, label, "Stalls", Money.Create(35, "JOD").Value).Value).ToArray(); show.Publish(2, now);
        var venue = new VenueRecord { Id = Guid.NewGuid(), Name = "Gate " + Guid.NewGuid(), Address = "Amman" };
        var hall = new HallRecord { Id = Guid.NewGuid(), VenueId = venue.Id, Name = "Main", Rows = 1, Columns = 2, Tier = "Stalls" };
        var users = Enumerable.Range(0, 2).Select(i => new UserRecord { Id = Guid.NewGuid(), Email = Guid.NewGuid() + "@EXAMPLE.TEST", DisplayName = "Gate " + i, PasswordHash = "test-only", Role = "Inspector" }).ToArray();
        await using var db = fixture.CreateContext(); db.Add(show); db.AddRange(seats); db.Add(venue); db.Add(hall); db.AddRange(users);
        db.Add(new HallBooking { EventId = show.Id.Value, HallId = hall.Id, HallRevision = 1, StartsAt = show.StartsAt, EndsAt = show.StartsAt.AddHours(2) });
        foreach (var user in users) db.Add(new VenueMembership { VenueId = venue.Id, UserId = user.Id, Permission = "Inspector" });
        await db.SaveChangesAsync();
        var customer = CustomerId.New(); var booking = new SqlBookingStore(factory, TimeProvider.System);
        var held = await booking.HoldAsync(new HoldCommand(show.Id, seats[0].Id, customer, Guid.NewGuid(), seats.Select(s => s.Id).ToArray()), CancellationToken.None);
        Assert.True(held.IsSuccess, held.Error?.Message);
        if (complete)
        {
            var paid = await booking.CompletePaymentAsync(new OrderId(held.Value.OrderId), customer, "gate-payment", CancellationToken.None); Assert.True(paid.IsSuccess);
            var message = await db.Set<OutboxMessage>().SingleAsync(x => x.Kind == EventKinds.OrderPaid && x.Payload.Contains(held.Value.OrderId.ToString()));
            await new ProjectionConsumer(factory, TimeProvider.System).HandleAsync("tickets", message.Id, message.Kind, System.Text.Encoding.UTF8.GetBytes(message.Payload), null, CancellationToken.None);
        }
        return (users[0].Id, users[1].Id, held.Value.OrderId, new(show.Id.Value, TicketCode.Create(Settings, held.Value.OrderId, customer.Value)));
    }
    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
        public Task<TicketFlowDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
    }
}
