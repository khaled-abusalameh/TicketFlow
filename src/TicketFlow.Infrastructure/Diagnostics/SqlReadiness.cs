using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Diagnostics;

public sealed class SqlReadiness(IDbContextFactory<TicketFlowDbContext> contexts) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            await using var db = await contexts.CreateDbContextAsync(deadline.Token);
            if (!await db.Database.CanConnectAsync(deadline.Token)) return HealthCheckResult.Unhealthy("SQL is unreachable.");
            return (await db.Database.GetPendingMigrationsAsync(deadline.Token)).Any()
                ? HealthCheckResult.Unhealthy("Schema migration is required.") : HealthCheckResult.Healthy();
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        { return HealthCheckResult.Unhealthy("SQL readiness probe failed.", error); }
    }
}
