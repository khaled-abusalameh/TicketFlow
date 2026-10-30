using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using TicketFlow.Application;

namespace TicketFlow.IntegrationTests;

public sealed class ApiContractTests
{
    [Fact]
    public async Task Server_time_is_utc_and_bounded_by_request_start_and_finish()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var before = DateTimeOffset.UtcNow;
        var time = await client.GetFromJsonAsync<ServerTime>("/api/v1/system/time", TestContextCancellation.Token);
        Assert.NotNull(time);
        Assert.Equal(TimeSpan.Zero, time.UtcNow.Offset);
        Assert.InRange(time.UtcNow, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Unknown_routes_return_problem_details_instead_of_an_empty_error()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/missing", TestContextCancellation.Token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Openapi_is_not_exposed_in_production()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host.UseEnvironment("Production"));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContextCancellation.Token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

internal static class TestContextCancellation
{
    public static CancellationToken Token => CancellationToken.None;
}
