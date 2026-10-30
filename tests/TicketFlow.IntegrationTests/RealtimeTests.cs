using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Realtime;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class RealtimeTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Authenticated_viewers_on_two_api_hosts_receive_a_shared_redis_backplane_update()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await using var first = Host(key);
        await using var second = Host(key);
        using var firstHttp = first.CreateClient();
        using var secondHttp = second.CreateClient();
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), "live-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seat = Seat.Create(show.Id, "A-1", "Stalls", Money.Create(35, "JOD").Value).Value;
        Assert.True(show.Publish(1, now).IsSuccess);
        await using (var db = fixture.CreateContext()) { db.AddRange(show, seat); await db.SaveChangesAsync(ct); }
        var token = first.Services.GetRequiredService<JwtTokens>().Issue(Guid.NewGuid(), "Customer").Token;
        await using var one = Connect(first, token);
        await using var two = Connect(second, token);
        var receivedOne = new TaskCompletionSource<SeatChange>(TaskCreationOptions.RunContinuationsAsynchronously);
        var receivedTwo = new TaskCompletionSource<SeatChange>(TaskCreationOptions.RunContinuationsAsynchronously);
        one.On<SeatChange>("SeatChanged", change => receivedOne.TrySetResult(change));
        two.On<SeatChange>("SeatChanged", change => receivedTwo.TrySetResult(change));
        await one.StartAsync(ct);
        await two.StartAsync(ct);
        Assert.Single((await one.InvokeAsync<SeatMap>("JoinEvent", show.Id.Value, ct)).Seats);
        Assert.Single((await two.InvokeAsync<SeatMap>("JoinEvent", show.Id.Value, ct)).Seats);
        await first.Services.GetRequiredService<SeatRealtimePublisher>().PublishAsync(new SeatChangedV1(show.Id.Value, seat.Id.Value), ct);
        var changes = await Task.WhenAll(receivedOne.Task.WaitAsync(ct), receivedTwo.Task.WaitAsync(ct));
        Assert.All(changes, change =>
        {
            Assert.Equal(seat.Id.Value, change.Seat.Id);
            Assert.Equal("Available", change.Seat.Status);
            Assert.Equal(16, change.Seat.Revision.Length);
        });
        await one.StopAsync(ct);
        await two.StopAsync(ct);
    }

    [Fact]
    public async Task Unauthenticated_clients_cannot_negotiate_the_seat_hub()
    {
        await using var host = Host(Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
        using var http = host.CreateClient();
        using var response = await http.PostAsync("/hubs/seats/negotiate?negotiateVersion=1", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private WebApplicationFactory<Program> Host(string key) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:Sql", fixture.ConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", fixture.Redis.Configuration);
        builder.UseSetting("Jwt:SigningKey", key);
    });

    private static HubConnection Connect(WebApplicationFactory<Program> host, string token) => new HubConnectionBuilder()
        .WithUrl("http://localhost/hubs/seats", options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => host.Server.CreateHandler();
            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
        }).Build();
}
