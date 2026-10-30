using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TicketFlow.IntegrationTests;

public sealed class ConfiguredApiFactory(SqlServerFixture fixture) : WebApplicationFactory<Program>
{
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Sql", fixture.ConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", fixture.Redis.Configuration);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Payments:FailureProbability", "0");
    }
}
