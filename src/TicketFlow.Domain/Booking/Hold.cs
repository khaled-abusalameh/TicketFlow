using TicketFlow.Domain.Common;

namespace TicketFlow.Domain.Booking;

public enum HoldStatus { Active, Consumed, Released }

public sealed class Hold
{
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(10);
    private Hold() { }

    public HoldId Id { get; private set; }
    public EventId EventId { get; private set; }
    public SeatId SeatId { get; private set; }
    public CustomerId CustomerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public HoldStatus Status { get; private set; }

    public static Result<Hold> Create(EventId eventId, SeatId seatId, CustomerId customerId, DateTimeOffset now)
    {
        if (eventId.Value == Guid.Empty || seatId.Value == Guid.Empty || customerId.Value == Guid.Empty)
        {
            return Result<Hold>.Failure("hold.identity", "Event, seat and customer identifiers are required.");
        }
        return Result<Hold>.Success(new Hold
        {
            Id = HoldId.New(),
            EventId = eventId,
            SeatId = seatId,
            CustomerId = customerId,
            CreatedAt = now.ToUniversalTime(),
            ExpiresAt = now.ToUniversalTime().Add(Duration),
        });
    }

    public bool IsActiveAt(DateTimeOffset now) => Status == HoldStatus.Active && now >= CreatedAt && now < ExpiresAt;

    public Result<Unit> Consume(CustomerId customerId, DateTimeOffset now)
    {
        if (CustomerId != customerId)
        {
            return Result<Unit>.Failure("hold.owner", "This hold belongs to another customer.");
        }
        if (!IsActiveAt(now))
        {
            return Result<Unit>.Failure("hold.expired", "The hold is no longer active. Choose your seat again.");
        }
        Status = HoldStatus.Consumed;
        return Result<Unit>.Success(Unit.Value);
    }

    public Result<Unit> Release(CustomerId customerId)
    {
        if (CustomerId != customerId || Status != HoldStatus.Active)
        {
            return Result<Unit>.Failure("hold.not_releasable", "Only the owner can release an active hold.");
        }
        Status = HoldStatus.Released;
        return Result<Unit>.Success(Unit.Value);
    }
}
