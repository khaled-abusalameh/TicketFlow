namespace TicketFlow.Infrastructure.Persistence;

public sealed class IdempotencyRecord
{
    public Guid CustomerId { get; init; }
    public Guid Key { get; init; }
    public string Operation { get; init; } = string.Empty;
    public string Request { get; init; } = string.Empty;
    public Guid OrderId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
