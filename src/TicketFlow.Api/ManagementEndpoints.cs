using System.Security.Claims;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Venues;
using TicketFlow.Domain.Common;

namespace TicketFlow.Api;

internal static class ManagementEndpoints
{
    public sealed record VenueUpdate(string Name, string Address, bool Active);
    public sealed record HallUpdate(string Name, int Rows, int Columns, string Tier, int Revision, bool Active);
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirst("sub")!.Value);
    private static IResult Reply<T>(Result<T> result) => result.IsSuccess ? Results.Ok(result.Value) : ApiEndpoints.Failure(result.Error!);

    public static void MapManagement(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/management").WithTags("Management").RequireAuthorization().RequireRateLimiting("booking");
        group.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        group.MapGet("/access", async (IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Results.Ok(await store.AccessAsync(Actor(user), ct))).Produces<ManagementAccess>();
        group.MapGet("/users", async (string? email, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.UsersAsync(Actor(user), email, ct))).Produces<IReadOnlyList<ManagedUser>>();
        group.MapPut("/permissions", async (PermissionChange draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.PermissionAsync(Actor(user), draft, ct))).Produces<Unit>();
        group.MapGet("/audit", async (IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.AuditAsync(Actor(user), ct))).Produces<IReadOnlyList<ManagementAudit>>();
        group.MapGet("/venues", async (IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.VenuesAsync(Actor(user), ct))).Produces<IReadOnlyList<VenueView>>();
        group.MapPost("/venues", async (VenueDraft draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.CreateVenueAsync(Actor(user), draft, ct))).Produces<VenueView>();
        group.MapPut("/venues/{venueId:guid}", async (Guid venueId, VenueUpdate draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.UpdateVenueAsync(Actor(user), venueId, new(draft.Name, draft.Address), draft.Active, ct))).Produces<Unit>();
        group.MapGet("/venues/{venueId:guid}/members", async (Guid venueId, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.MembersAsync(Actor(user), venueId, ct))).Produces<IReadOnlyList<VenueMember>>();
        group.MapPut("/venues/{venueId:guid}/members", async (Guid venueId, MemberChange draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.MemberAsync(Actor(user), venueId, draft, ct))).Produces<Unit>();
        group.MapDelete("/venues/{venueId:guid}/members/{userId:guid}", async (Guid venueId, Guid userId, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.RemoveMemberAsync(Actor(user), venueId, userId, ct))).Produces<Unit>();
        group.MapGet("/venues/{venueId:guid}/halls", async (Guid venueId, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.HallsAsync(Actor(user), venueId, ct))).Produces<IReadOnlyList<HallView>>();
        group.MapPost("/venues/{venueId:guid}/halls", async (Guid venueId, HallDraft draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.SaveHallAsync(Actor(user), venueId, null, draft, true, ct))).Produces<HallView>();
        group.MapPut("/venues/{venueId:guid}/halls/{hallId:guid}", async (Guid venueId, Guid hallId, HallUpdate draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.SaveHallAsync(Actor(user), venueId, hallId, new(draft.Name, draft.Rows, draft.Columns, draft.Tier, draft.Revision), draft.Active, ct))).Produces<HallView>();
        group.MapPost("/events", async (ManagedEventDraft draft, IVenueManagement store, ClaimsPrincipal user, CancellationToken ct) => Reply(await store.CreateEventAsync(Actor(user), draft, ct))).Produces<EventDetails>();
    }
}
