using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Admission;

public sealed record GateRequest(Guid EventId, string Code);
public sealed record GateTicket(Guid OrderId, EventDetails Event, IReadOnlyList<string> Seats, string Status, DateTimeOffset? AdmittedAt, string? AdmittedBy) { public Guid? SeatId { get; init; } }
public sealed record AdmissionEntry(Guid OrderId, IReadOnlyList<string> Seats, DateTimeOffset AdmittedAt, string AdmittedBy) { public Guid? SeatId { get; init; } }
public interface IAdmissionStore
{
    Task<Result<IReadOnlyList<EventDetails>>> EventsAsync(Guid actor, CancellationToken ct);
    Task<Result<GateTicket>> InspectAsync(Guid actor, GateRequest request, CancellationToken ct);
    Task<Result<GateTicket>> AdmitAsync(Guid actor, GateRequest request, Guid key, CancellationToken ct);
    Task<Result<IReadOnlyList<AdmissionEntry>>> HistoryAsync(Guid actor, Guid eventId, CancellationToken ct);
}
