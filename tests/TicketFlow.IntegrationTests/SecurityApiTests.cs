using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Security;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class SecurityApiTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Readiness_checks_the_migrated_database_and_returns_a_safe_correlation_id()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        http.DefaultRequestHeaders.Add("X-Correlation-ID", "ticketflow-readiness-check");
        using var live = await http.GetAsync("/health/live", CancellationToken.None);
        using var ready = await http.GetAsync("/health/ready", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("ticketflow-readiness-check", ready.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task Rotation_detects_reuse_and_revokes_the_successor_refresh_token()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        var email = Guid.NewGuid().ToString("N") + "@example.test";
        using var registration = await http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "a long test passphrase", "نور الخطيب", false), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
        var original = RefreshCookie(registration);
        Assert.Contains("httponly", registration.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", registration.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        using var rotated = await RefreshAsync(http, original);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var next = RefreshCookie(rotated);
        Assert.NotEqual(original, next);
        using var replay = await RefreshAsync(http, original);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        using var revoked = await RefreshAsync(http, next);
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        await using var db = fixture.CreateContext();
        Assert.False(await db.Set<RefreshCredential>().AnyAsync(x => x.Hash == original || x.Hash == next, CancellationToken.None));
        using var login = await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "a long test passphrase"), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("audience")]
    [InlineData("issuer")]
    [InlineData("expired")]
    public async Task Invalid_jwt_algorithms_audience_issuer_and_expiration_are_rejected(string attack)
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        var now = DateTime.UtcNow;
        var signing = attack == "none" ? null : new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(host.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(attack == "issuer" ? "another-issuer" : "ticketflow", attack == "audience" ? null : "ticketflow-api",
            [new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", "Customer")],
            now.AddMinutes(-10), attack == "expired" ? now.AddMinutes(-5) : now.AddMinutes(5), signing);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        using var response = await http.GetAsync("/api/v1/orders/" + Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Guessing_another_customers_order_id_cannot_read_or_pay_it()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        var (show, seat) = await SeedAsync();
        var tokens = host.Services.GetRequiredService<JwtTokens>();
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Customer").Token);
        http.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var held = await http.PostAsJsonAsync($"/api/v1/events/{show.Id}/holds", new { SeatId = seat.Id.Value }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, held.StatusCode);
        var order = (await held.Content.ReadFromJsonAsync<BookingReceipt>(CancellationToken.None))!;
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Customer").Token);
        using var read = await http.GetAsync("/api/v1/orders/" + order.OrderId, CancellationToken.None);
        using var pay = await http.PostAsync($"/api/v1/orders/{order.OrderId}/payment", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, pay.StatusCode);
    }

    [Fact]
    public async Task Organizer_policy_and_resource_ownership_both_protect_publication()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        var (show, _) = await SeedAsync();
        var tokens = host.Services.GetRequiredService<JwtTokens>();
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Customer").Token);
        using var role = await http.PostAsync($"/api/v1/organizer/events/{show.Id}/publish", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, role.StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Organizer").Token);
        using var ownership = await http.PostAsync($"/api/v1/organizer/events/{show.Id}/publish", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, ownership.StatusCode);
    }

    [Fact]
    public async Task Login_limits_return_problem_details_and_retry_after()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var failed = await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("absent@example.test", "test passphrase"), CancellationToken.None);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }
        using var limited = await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("absent@example.test", "test passphrase"), CancellationToken.None);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Event_etags_support_conditional_get_and_discovery_uses_the_sql_specification()
    {
        var (show, _) = await SeedAsync();
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        using var first = await http.GetAsync("/api/v1/events/" + show.Id, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        http.DefaultRequestHeaders.IfNoneMatch.Add(first.Headers.ETag!);
        using var cached = await http.GetAsync("/api/v1/events/" + show.Id, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotModified, cached.StatusCode);
        using var search = await http.GetAsync("/api/v1/events?q=Amman", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
    }

    private static string RefreshCookie(HttpResponseMessage response) => response.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];

    private static async Task<HttpResponseMessage> RefreshAsync(HttpClient http, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Cookie", "tf_refresh=" + token);
        request.Headers.Add("X-TicketFlow-Request", "1");
        return await http.SendAsync(request, CancellationToken.None);
    }

    private async Task<(Event Show, Seat Seat)> SeedAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), "security-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seat = Seat.Create(show.Id, "A-1", "Stalls", Money.Create(35, "JOD").Value).Value;
        Assert.True(show.Publish(1, now).IsSuccess);
        await using var db = fixture.CreateContext();
        db.AddRange(show, seat);
        await db.SaveChangesAsync(CancellationToken.None);
        return (show, seat);
    }
}
