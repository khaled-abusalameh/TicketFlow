using TicketFlow.Application.Catalog;
using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Venues;

public sealed record ManagementAccess(bool Administrator, bool VenueManager, bool Organizer) { public bool Inspector { get; init; } }
public sealed record ManagedUser(Guid Id, string Email, string DisplayName, string Permission);
public sealed record PermissionChange(string Email, string Permission);
public sealed record VenueDraft(string Name, string Address);
public sealed record VenueView(Guid Id, string Name, string Address, bool Active, bool CanManage);
public sealed record HallDraft(string Name, int Rows, int Columns, string Tier, int Revision);
public sealed record HallView(Guid Id, Guid VenueId, string Name, int Rows, int Columns, string Tier, int Revision, bool Active);
public sealed record VenueMember(Guid UserId, string Email, string DisplayName, string Permission);
public sealed record MemberChange(string Email, string Permission);
public sealed record ManagedEventDraft(Guid HallId, int HallRevision, string Slug, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, decimal Amount, string Currency);
public sealed record ManagementAudit(Guid Id, Guid ActorId, string Action, string Target, DateTimeOffset At);

public interface IVenueManagement
{
    Task<ManagementAccess> AccessAsync(Guid actor, CancellationToken ct);
    Task<Result<IReadOnlyList<ManagedUser>>> UsersAsync(Guid actor, string? email, CancellationToken ct);
    Task<Result<Unit>> PermissionAsync(Guid actor, PermissionChange change, CancellationToken ct);
    Task<Result<IReadOnlyList<ManagementAudit>>> AuditAsync(Guid actor, CancellationToken ct);
    Task<Result<IReadOnlyList<VenueView>>> VenuesAsync(Guid actor, CancellationToken ct);
    Task<Result<VenueView>> CreateVenueAsync(Guid actor, VenueDraft draft, CancellationToken ct);
    Task<Result<Unit>> UpdateVenueAsync(Guid actor, Guid venue, VenueDraft draft, bool active, CancellationToken ct);
    Task<Result<IReadOnlyList<VenueMember>>> MembersAsync(Guid actor, Guid venue, CancellationToken ct);
    Task<Result<Unit>> MemberAsync(Guid actor, Guid venue, MemberChange change, CancellationToken ct);
    Task<Result<Unit>> RemoveMemberAsync(Guid actor, Guid venue, Guid user, CancellationToken ct);
    Task<Result<IReadOnlyList<HallView>>> HallsAsync(Guid actor, Guid venue, CancellationToken ct);
    Task<Result<HallView>> SaveHallAsync(Guid actor, Guid venue, Guid? hall, HallDraft draft, bool active, CancellationToken ct);
    Task<Result<EventDetails>> CreateEventAsync(Guid actor, ManagedEventDraft draft, CancellationToken ct);
}
