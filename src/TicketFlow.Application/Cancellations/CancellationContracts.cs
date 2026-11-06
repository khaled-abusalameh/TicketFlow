using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
namespace TicketFlow.Application.Cancellations;

public sealed record CancellationRequest(string Reason);
public sealed record CancellationView(string Status, decimal RefundAmount, string Currency, string Reason, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt, string? RefundReference);
public sealed record BookingManagement(Guid OrderId, EventDetails Event, IReadOnlyList<BookedSeat> Seats, string Status, decimal Amount, string Currency, bool CanCancel, string? BlockedReason, CancellationView? Cancellation)
{
    public IReadOnlyList<SeatCancellationStatus> SeatStatuses { get; init; } = [];
    public bool EventCancelled { get; init; }
    public decimal RefundedAmount { get; init; }
    public decimal RefundPendingAmount { get; init; }
}
public sealed record SeatCancellationStatus(Guid SeatId, string Status, bool CanCancel, string? BlockedReason, CancellationView? Cancellation);
public interface ICancellationStore
{
    Task<IReadOnlyList<BookingManagement>> MineAsync(Guid actor, CancellationToken ct);
    Task<Result<BookingManagement>> GetAsync(Guid actor, Guid orderId, CancellationToken ct);
    Task<Result<BookingManagement>> RequestSeatAsync(Guid actor, Guid orderId, Guid seatId, Guid key, string reason, CancellationToken ct);
    Task<Result<BookingManagement>> RequestAsync(Guid actor, Guid orderId, Guid key, string reason, CancellationToken ct);
}
