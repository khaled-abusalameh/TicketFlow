using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Messaging;

public sealed class OutboxPump(IDbContextFactory<TicketFlowDbContext> contexts, IMessagePublisher publisher, TimeProvider clock, ILogger<OutboxPump> logger)
{
    public static readonly ActivitySource Activities = new("TicketFlow.Messaging");

    public async Task<bool> DispatchOneAsync(CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow();
        var messages = await db.Set<OutboxMessage>().FromSqlInterpolated($"SELECT TOP (1) * FROM dbo.Outbox WITH (UPDLOCK, READPAST, ROWLOCK) WHERE PublishedAt IS NULL AND NextAttemptAt <= {now} ORDER BY OccurredAt, Id").ToListAsync(ct);
        var message = messages.SingleOrDefault();
        if (message is null) return false;
        using var activity = Activities.StartActivity("outbox.publish", ActivityKind.Producer, message.TraceParent);
        activity?.SetTag("messaging.message.id", message.Id);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await publisher.PublishAsync(message, deadline.Token);
            message.PublishedAt = clock.GetUtcNow();
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            message.Attempts++;
            var delay = Math.Min(60, Math.Pow(2, Math.Min(message.Attempts, 6))) + Random.Shared.NextDouble();
            message.NextAttemptAt = clock.GetUtcNow().AddSeconds(delay);
            activity?.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
            logger.LogWarning(error, "Outbox publication {MessageId} attempt {Attempt} failed", message.Id, message.Attempts);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
