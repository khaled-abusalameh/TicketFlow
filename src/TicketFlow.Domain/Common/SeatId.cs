namespace TicketFlow.Domain.Common;

public readonly record struct SeatId(Guid Value)
{
    public static SeatId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
