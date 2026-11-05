using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Booking;

public sealed class Seat
{
    private Seat() { }

    public SeatId Id { get; private set; }
    public EventId EventId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string Tier { get; private set; } = string.Empty;
    public Money Price { get; private set; } = null!;
    public HoldId? ActiveHoldId { get; private set; }
    public DateTimeOffset? HoldExpiresAt { get; private set; }
    public OrderId? SoldOrderId { get; private set; }

    public static Result<Seat> Create(EventId eventId, string label, string tier, Money price)
    {
        if (eventId.Value == Guid.Empty || string.IsNullOrWhiteSpace(label) || label.Trim().Length > 20
            || string.IsNullOrWhiteSpace(tier) || tier.Trim().Length > 60 || price is null)
        {
            return Result<Seat>.Failure("seat.details", "A seat needs an event, label, tier and valid price.");
        }
        return Result<Seat>.Success(new Seat
        {
            Id = SeatId.New(),
            EventId = eventId,
            Label = label.Trim(),
            Tier = tier.Trim(),
            Price = price,
        });
    }

    public Result<Unit> Reserve(Hold hold, DateTimeOffset now)
    {
        if (hold.SeatId != Id || hold.EventId != EventId || !hold.IsActiveAt(now))
        {
            return Result<Unit>.Failure("seat.invalid_hold", "The hold must be active and refer to this seat.");
        }
        if (SoldOrderId is not null || (ActiveHoldId is not null && HoldExpiresAt > now))
        {
            return Result<Unit>.Failure("seat.unavailable", "Another customer already holds or owns this seat.");
        }
        ActiveHoldId = hold.Id;
        HoldExpiresAt = hold.ExpiresAt;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Sell(Hold hold, OrderId orderId, CustomerId customerId, DateTimeOffset now)
    {
        if (orderId.Value == Guid.Empty || SoldOrderId is not null || ActiveHoldId != hold.Id
            || hold.SeatId != Id || hold.CustomerId != customerId || !hold.IsActiveAt(now) || HoldExpiresAt <= now)
        {
            return Result<Unit>.Failure("seat.hold_lost", "The seat can only be sold against its current owner's active hold.");
        }
        SoldOrderId = orderId;
        ActiveHoldId = null;
        HoldExpiresAt = null;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> ReleaseSale(OrderId orderId)
    {
        if (SoldOrderId != orderId) return Result<Unit>.Failure("seat.sale_owner", "Only the current sold order can release this seat.");
        SoldOrderId = null;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Release(HoldId holdId)
    {
        if (ActiveHoldId != holdId)
        {
            return Result<Unit>.Failure("seat.stale_hold", "An old hold cannot release a newer reservation.");
        }
        ActiveHoldId = null;
        HoldExpiresAt = null;
        return Result<Unit>.Success(Unit.Value);
    }
}
