namespace TicketFlow.Domain.Common;

public readonly record struct HoldId(Guid Value)
{
    public static HoldId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
