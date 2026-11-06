using System.Security.Claims;
using TicketFlow.Application.Cancellations;
namespace TicketFlow.Api;

internal static class EventCancellationEndpoints
{
    public static void MapEventCancellations(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/event-cancellations").RequireAuthorization().RequireRateLimiting("booking").WithTags("Event cancellations");
        group.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        group.MapGet("", async (IEventCancellationStore store, HttpContext ctx, CancellationToken ct) => Results.Ok(await store.ListAsync(Actor(ctx), ct))).Produces<IReadOnlyList<ManagedCancellationEvent>>();
        group.MapGet("/{eventId:guid}", async (Guid eventId, int? offset, IEventCancellationStore store, HttpContext ctx, CancellationToken ct) =>
        { var r = await store.GetAsync(Actor(ctx), eventId, offset ?? 0, ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<EventCancellationView>().ProducesProblem(404).ProducesProblem(400);
        group.MapPost("/{eventId:guid}", async (Guid eventId, CancellationRequest request, IEventCancellationStore store, HttpContext ctx, CancellationToken ct) =>
        {
            Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key);
            var r = await store.CancelAsync(Actor(ctx), eventId, key, request.Reason, ct);
            return r.IsSuccess ? Results.Accepted($"/api/v1/event-cancellations/{eventId}", r.Value) : ApiEndpoints.Failure(r.Error!);
        }).Produces<EventCancellationView>(202).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);
    }
    private static Guid Actor(HttpContext ctx) => Guid.Parse(ctx.User.FindFirstValue("sub")!);
}
