using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TicketFlow.IntegrationTests;

public sealed class ConfiguredApiFactory(SqlServerFixture fixture) : WebApplicationFactory<Program>
{
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    public async Task<string> OrganizerTokenAsync(Guid? id = null)
    {
        var user = new TicketFlow.Infrastructure.Security.UserRecord { Id = id ?? Guid.NewGuid(), Email = Guid.NewGuid() + "@example.test", DisplayName = "Test organizer", Role = "Organizer", PasswordHash = "fixture-no-login" };
        await using var db = fixture.CreateContext();
        db.Add(user);
        await db.SaveChangesAsync();
        return Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<TicketFlow.Infrastructure.Security.JwtTokens>(Services).Issue(user.Id, "Organizer").Token;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Sql", fixture.ConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", fixture.Redis.Configuration);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Payments:FailureProbability", "0");
    }
}
