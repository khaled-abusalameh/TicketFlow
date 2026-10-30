using System.Diagnostics;
using System.Text.Json;

namespace TicketFlow.Infrastructure.Messaging;

public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Payload { get; init; } = string.Empty;
    public string? TraceParent { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }

    public static OutboxMessage Create<T>(string kind, T data, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Kind = kind,
        Payload = JsonSerializer.Serialize(data),
        OccurredAt = now,
        NextAttemptAt = now,
        TraceParent = Activity.Current?.Id,
    };
}

public sealed class InboxReceipt
{
    public Guid MessageId { get; init; }
    public string Consumer { get; init; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; init; }
}

public sealed class TicketDocument
{
    public Guid OrderId { get; init; }
    public Guid CustomerId { get; init; }
    public byte[] Pdf { get; init; } = [];
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class CustomerNotification
{
    public Guid OrderId { get; init; }
    public Guid CustomerId { get; init; }
    public string Message { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class RevenueFact
{
    public Guid OrderId { get; init; }
    public Guid EventId { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public DateTimeOffset PaidAt { get; init; }
}
