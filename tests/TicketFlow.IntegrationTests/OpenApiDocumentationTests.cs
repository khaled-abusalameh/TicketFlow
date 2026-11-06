using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TicketFlow.IntegrationTests;

public sealed class OpenApiDocumentationTests
{
    private static WebApplicationFactory<Program> Factory(string environment) => new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseEnvironment(environment);
        // Registers the real endpoints without opening SQL/Redis or needing persistent secrets.
        host.UseSetting("ConnectionStrings:Sql", "Server=127.0.0.1;Database=ContractOnly;Integrated Security=true");
        host.UseSetting("ConnectionStrings:Redis", "");
        host.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
    });

    [Fact]
    public async Task Complete_contract_has_security_headers_binary_types_and_stable_examples()
    {
        await using var factory = Factory("Development");
        using var client = factory.CreateClient();
        var json = await client.GetStringAsync("/openapi/v1.json");
        var spec = JsonNode.Parse(json)!;
        var paths = spec["paths"]!.AsObject();
        Assert.Equal(49, paths.Sum(path => path.Value!.AsObject().Count));
        var ids = new HashSet<string>();
        foreach (var path in paths)
        {
            Assert.StartsWith("/api/v1/", path.Key);
            foreach (var method in path.Value!.AsObject())
            {
                Assert.True(ids.Add(method.Value!["operationId"]!.GetValue<string>()));
                Assert.False(string.IsNullOrWhiteSpace(method.Value["summary"]!.GetValue<string>()));
                Assert.False(string.IsNullOrWhiteSpace(method.Value["description"]!.GetValue<string>()));
            }
        }
        Assert.Null(paths["/api/v1/events"]!["get"]!["security"]);
        Assert.NotNull(paths["/api/v1/tickets"]!["get"]!["security"]![0]!["Bearer"]);
        Assert.NotNull(paths["/api/v1/organizer/dashboard"]!["get"]!["responses"]!["403"]);
        var hold = paths["/api/v1/events/{eventId}/holds"]!["post"]!;
        Assert.Contains(hold["parameters"]!.AsArray(), parameter => parameter!["name"]!.GetValue<string>() == "Idempotency-Key" && parameter["required"]!.GetValue<bool>());
        Assert.NotNull(hold["responses"]!["429"]!["headers"]!["Retry-After"]);
        Assert.Equal("binary", paths["/api/v1/tickets/{id}/download"]!["get"]!["responses"]!["200"]!["content"]!["application/pdf"]!["schema"]!["format"]!.GetValue<string>());
        Assert.NotNull(paths["/api/v1/reports"]!["post"]!["responses"]!["202"]!["headers"]!["Location"]);
        Assert.NotNull(paths["/api/v1/events/{eventId}"]!["get"]!["responses"]!["304"]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/tickets")).StatusCode);
        var ui = await client.GetStringAsync("/scalar/v1");
        Assert.Contains("TicketFlow API v1", ui);
        Assert.Contains("Bearer", ui);
        if (Environment.GetEnvironmentVariable("OPENAPI_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            await File.WriteAllTextAsync(output, Canonical(spec).ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    [InlineData("/scalar/v1")]
    public async Task Documentation_is_absent_in_production_with_the_full_api_configured(string path)
    {
        await using var factory = Factory("Production");
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/tickets")).StatusCode);
    }

    private static JsonNode Canonical(JsonNode value) => value switch
    {
        JsonObject obj => new JsonObject(obj.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => KeyValuePair.Create(item.Key, item.Value is null ? null : Canonical(item.Value)))),
        JsonArray array => new JsonArray(array.Select(item => item is null ? null : Canonical(item)).ToArray()),
        _ => value.DeepClone(),
    };
}
