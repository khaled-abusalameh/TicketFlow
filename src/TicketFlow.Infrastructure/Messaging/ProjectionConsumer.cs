using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Messaging;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Messaging;

public sealed class PoisonMessageException(string message) : Exception(message);

public sealed class ProjectionConsumer(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock)
{
    public async Task HandleAsync(string consumer, Guid messageId, string kind, ReadOnlyMemory<byte> body, string? traceParent, CancellationToken ct)
    {
        if (kind != EventKinds.OrderPaid || consumer is not ("tickets" or "notifications" or "analytics"))
            throw new PoisonMessageException("Unsupported event schema or consumer.");
        OrderPaidV1 data;
        try { data = JsonSerializer.Deserialize<OrderPaidV1>(body.Span) ?? throw new PoisonMessageException("Missing payload."); }
        catch (JsonException) { throw new PoisonMessageException("Invalid JSON payload."); }
        if (messageId == Guid.Empty || data.OrderId == Guid.Empty || data.CustomerId == Guid.Empty || data.EventId == Guid.Empty
            || data.SeatId == Guid.Empty || !Money.Create(data.Amount, data.Currency).IsSuccess || data.PaidAt == default)
            throw new PoisonMessageException("Invalid event fields.");
        using var activity = OutboxPump.Activities.StartActivity("consume." + consumer, ActivityKind.Consumer, traceParent);
        activity?.SetTag("messaging.message.id", messageId);
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var resource = $"ticketflow:inbox:{consumer}:{data.OrderId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r = sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r < 0 THROW 51003, 'Inbox lock unavailable', 1;", ct);
        if (await db.Set<InboxReceipt>().AnyAsync(x => x.Consumer == consumer && x.MessageId == messageId, ct)) return;
        var now = clock.GetUtcNow();
        // Business-key uniqueness also protects against the same order arriving under a different message identifier.
        switch (consumer)
        {
            case "tickets":
                if (!await db.Set<TicketDocument>().AnyAsync(x => x.OrderId == data.OrderId, ct))
                    db.Add(new TicketDocument { OrderId = data.OrderId, CustomerId = data.CustomerId, Pdf = TicketPdf.Create(data), CreatedAt = now });
                break;
            case "notifications":
                if (!await db.Set<CustomerNotification>().AnyAsync(x => x.OrderId == data.OrderId, ct))
                    db.Add(new CustomerNotification { OrderId = data.OrderId, CustomerId = data.CustomerId, Message = "Your booking is confirmed. Your ticket is ready in My Tickets.", CreatedAt = now });
                break;
            case "analytics":
                if (!await db.Set<RevenueFact>().AnyAsync(x => x.OrderId == data.OrderId, ct))
                    db.Add(new RevenueFact { OrderId = data.OrderId, EventId = data.EventId, Amount = data.Amount, Currency = data.Currency, PaidAt = data.PaidAt });
                break;
        }
        db.Add(new InboxReceipt { Consumer = consumer, MessageId = messageId, ProcessedAt = now });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
