using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;
namespace TicketFlow.Application.Cancellations;

public sealed record ManagedCancellationEvent(Guid Id, string Title, DateTimeOffset StartsAt, string Status);
public sealed record EventRefundTotal(string Currency, decimal PaidAmount, decimal RefundedAmount, decimal RemainingAmount);
public sealed record EventRefundBooking(Guid OrderId, string Status, decimal PaidAmount, decimal RefundedAmount, string Currency, int Attempts, string? LastError);
public sealed record EventCancellationView(EventDetails Event, string Status, bool CanCancel, string? BlockedReason, string? Reason,
    DateTimeOffset? RequestedAt, int TotalBookings, int CompletedBookings, int PendingBookings, int RetryingBookings,
    IReadOnlyList<EventRefundTotal> Totals, IReadOnlyList<EventRefundBooking> Bookings, int Offset);
public interface IEventCancellationStore
{
    Task<IReadOnlyList<ManagedCancellationEvent>> ListAsync(Guid actor, CancellationToken ct);
    Task<Result<EventCancellationView>> GetAsync(Guid actor, Guid eventId, int offset, CancellationToken ct);
    Task<Result<EventCancellationView>> CancelAsync(Guid actor, Guid eventId, Guid key, string reason, CancellationToken ct);
}
