using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Experience;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class ExperienceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Tickets_details_downloads_and_signed_codes_enforce_customer_and_organizer_ownership()
    {
        var owner = CustomerId.New();
        var customer = CustomerId.New();
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(owner, "experience-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seat = Seat.Create(show.Id, "B14", "Stalls", Money.Create(35, "JOD").Value).Value;
        show.Publish(1, now);
        await using var db = fixture.CreateContext();
        db.AddRange(show, seat);
        await db.SaveChangesAsync(CancellationToken.None);
        await using var host = new ConfiguredApiFactory(fixture);
        using var client = host.CreateClient();
        var tokens = host.Services.GetRequiredService<JwtTokens>();
        async Task SignIn(Guid id, string role) => client.DefaultRequestHeaders.Authorization = new("Bearer", role == "Organizer" ? await host.OrganizerTokenAsync(id) : tokens.Issue(id, role).Token);
        await SignIn(customer.Value, "Customer");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var held = await client.PostAsJsonAsync("/api/v1/events/" + show.Id.Value + "/holds", new { SeatId = seat.Id.Value }, CancellationToken.None);
        held.EnsureSuccessStatusCode();
        var receipt = (await held.Content.ReadFromJsonAsync<BookingReceipt>(CancellationToken.None))!;
        using var paid = await client.PostAsJsonAsync("/api/v1/orders/" + receipt.OrderId + "/payment", new { }, CancellationToken.None);
        paid.EnsureSuccessStatusCode();
        var tickets = (await client.GetFromJsonAsync<TicketView[]>("/api/v1/tickets", CancellationToken.None))!;
        Assert.Single(tickets);
        Assert.False(tickets[0].Ready);
        Assert.Null(tickets[0].QrPayload);
        using var preparingDownload = await client.GetAsync("/api/v1/tickets/" + receipt.OrderId + "/download", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, preparingDownload.StatusCode);
        var details = await client.GetFromJsonAsync<OrderDetails>("/api/v1/orders/" + receipt.OrderId + "/details", CancellationToken.None);
        Assert.Equal("B14", details!.SeatLabel);
        db.Add(new TicketDocument { OrderId = receipt.OrderId, CustomerId = customer.Value, Pdf = "%PDF-1.4 test fixture"u8.ToArray(), CreatedAt = now });
        db.Add(new CustomerNotification { OrderId = receipt.OrderId, CustomerId = customer.Value, Message = "Your ticket is ready.", CreatedAt = now });
        await db.SaveChangesAsync(CancellationToken.None);
        tickets = (await client.GetFromJsonAsync<TicketView[]>("/api/v1/tickets", CancellationToken.None))!;
        Assert.True(tickets[0].Ready);
        Assert.StartsWith("TF1.", tickets[0].QrPayload);
        Assert.Single((await client.GetFromJsonAsync<NotificationView[]>("/api/v1/notifications", CancellationToken.None))!);
        using var ownDownload = await client.GetAsync("/api/v1/tickets/" + receipt.OrderId + "/download", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, ownDownload.StatusCode);
        Assert.Equal("application/pdf", ownDownload.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(await ownDownload.Content.ReadAsByteArrayAsync(CancellationToken.None), 0, 5));
        Assert.Contains("no-store", ownDownload.Headers.CacheControl!.ToString());
        await SignIn(Guid.NewGuid(), "Customer");
        Assert.Empty((await client.GetFromJsonAsync<TicketView[]>("/api/v1/tickets", CancellationToken.None))!);
        Assert.Empty((await client.GetFromJsonAsync<NotificationView[]>("/api/v1/notifications", CancellationToken.None))!);
        using var otherDetails = await client.GetAsync("/api/v1/orders/" + receipt.OrderId + "/details", CancellationToken.None);
        using var otherDownload = await client.GetAsync("/api/v1/tickets/" + receipt.OrderId + "/download", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, otherDetails.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherDownload.StatusCode);
        await SignIn(owner.Value, "Organizer");
        await using var scope = host.Services.CreateAsyncScope();
        // Exercise translation directly as well, so SQL-adapter failures retain their diagnostic stack.
        await scope.ServiceProvider.GetRequiredService<IExperienceStore>().DashboardAsync(owner.Value, CancellationToken.None);
        var dashboard = (await client.GetFromJsonAsync<Dashboard>("/api/v1/organizer/dashboard", CancellationToken.None))!;
        Assert.Equal(35, Assert.Single(dashboard.Revenue).Amount);
        Assert.Equal(1, Assert.Single(dashboard.Tiers).Sold);
        Assert.Equal(35, Assert.Single(dashboard.Sales).Amount);
        using var valid = await client.PostAsJsonAsync("/api/v1/organizer/tickets/validate", new { Code = tickets[0].QrPayload }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        using var tampered = await client.PostAsJsonAsync("/api/v1/organizer/tickets/validate", new { Code = tickets[0].QrPayload + "x" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, tampered.StatusCode);
        await SignIn(Guid.NewGuid(), "Organizer");
        Assert.Empty((await client.GetFromJsonAsync<Dashboard>("/api/v1/organizer/dashboard", CancellationToken.None))!.Events);
        using var wrongOrganizer = await client.PostAsJsonAsync("/api/v1/organizer/tickets/validate", new { Code = tickets[0].QrPayload }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, wrongOrganizer.StatusCode);
    }
}

