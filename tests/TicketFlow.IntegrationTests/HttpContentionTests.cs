using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketFlow.Application.Booking;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class HttpContentionTests(SqlServerFixture fixture)
{
    [Fact]
    public Task Hundreds_of_authenticated_http_requests_create_exactly_one_hold_and_paid_order()
        => RunAsync(256, 1);

    [Fact]
    [Trait("Category", "Load")]
    public Task Five_thousand_customers_compete_for_five_hundred_seats_without_duplicate_sales()
        => RunAsync(5_000, 500);

    private async Task RunAsync(int users, int seatCount)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var ct = timeout.Token;
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        http.Timeout = TimeSpan.FromMinutes(3);
        var tokens = host.Services.GetRequiredService<JwtTokens>();
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), "race-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seats = Enumerable.Range(1, seatCount).Select(i => Seat.Create(show.Id, "A-" + i, "Stalls", Money.Create(35, "JOD").Value).Value).ToArray();
        Assert.True(show.Publish(seatCount, now).IsSuccess);
        await using (var db = fixture.CreateContext()) { db.Add(show); db.AddRange(seats); await db.SaveChangesAsync(ct); }
        var winners = new ConcurrentBag<(Guid Customer, BookingReceipt Order)>();
        var durations = new ConcurrentBag<double>();
        var started = Stopwatch.GetTimestamp();
        await Parallel.ForEachAsync(Enumerable.Range(0, users), new ParallelOptions { MaxDegreeOfParallelism = 256, CancellationToken = ct }, async (index, token) =>
        {
            var customer = Guid.NewGuid();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/events/{show.Id}/holds");
            request.Headers.Authorization = new("Bearer", tokens.Issue(customer, "Customer").Token);
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            // Adjacent contenders target the same seat so bounded concurrency still produces hot inventory rows.
            request.Content = JsonContent.Create(new { SeatId = seats[index / (users / seatCount)].Id.Value });
            var began = Stopwatch.GetTimestamp();
            using var response = await http.SendAsync(request, token);
            durations.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.ServiceUnavailable });
            if (response.StatusCode == HttpStatusCode.Created) winners.Add((customer, (await response.Content.ReadFromJsonAsync<BookingReceipt>(token))!));
        });
        var holdSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        Assert.Equal(seatCount, winners.Count);
        await Parallel.ForEachAsync(winners, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = ct }, async (winner, token) =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/orders/{winner.Order.OrderId}/payment");
            request.Headers.Authorization = new("Bearer", tokens.Issue(winner.Customer, "Customer").Token);
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await http.SendAsync(request, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("Paid", (await response.Content.ReadFromJsonAsync<BookingReceipt>(token))!.Status);
        });
        await using var verify = fixture.CreateContext();
        Assert.Equal(seatCount, await verify.Orders.CountAsync(x => x.EventId == show.Id, ct));
        Assert.Equal(seatCount, await verify.Seats.CountAsync(x => x.EventId == show.Id && x.SoldOrderId != null, ct));
        Assert.Equal(seatCount, winners.Select(x => x.Order.SeatId).Distinct().Count());
        var samples = durations.Order().ToArray();
        var report = new
        {
            Users = users,
            Seats = seatCount,
            MaxInFlight = 256,
            Winners = winners.Count,
            DuplicateSales = winners.Count - winners.Select(x => x.Order.SeatId).Distinct().Count(),
            HoldSeconds = holdSeconds,
            HoldRequestsPerSecond = users / holdSeconds,
            HoldMedianMs = samples[samples.Length / 2],
            HoldP95Ms = samples[(int)(samples.Length * 0.95) - 1],
            Transport = "WebApplicationFactory/TestServer; real SQL and Redis; excludes network/proxy",
            Runtime = RuntimeInformation.FrameworkDescription,
            OS = RuntimeInformation.OSDescription,
            Environment.ProcessorCount,
        };
        var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("TICKETFLOW_EVIDENCE") ?? "artifacts/http");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"http-{users}-{seatCount}.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), ct);
    }
}
