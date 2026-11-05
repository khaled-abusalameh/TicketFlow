using System.Security.Claims;
using TicketFlow.Application.Admission;
namespace TicketFlow.Api;

internal static class AdmissionEndpoints
{
    public static void MapAdmission(this WebApplication app)
    {
        var gate = app.MapGroup("/api/v1/gate").RequireAuthorization().RequireRateLimiting("booking").WithTags("Admission");
        gate.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        gate.MapGet("/events", async (IAdmissionStore store, HttpContext ctx, CancellationToken ct) =>
        { var r = await store.EventsAsync(Actor(ctx), ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<IReadOnlyList<TicketFlow.Application.Catalog.EventDetails>>().ProducesProblem(403);
        gate.MapPost("/inspect", async (GateRequest request, IAdmissionStore store, HttpContext ctx, CancellationToken ct) =>
        { var r = await store.InspectAsync(Actor(ctx), request, ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<GateTicket>().ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);
        gate.MapPost("/admit", async (GateRequest request, IAdmissionStore store, HttpContext ctx, CancellationToken ct) =>
        { Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key); var r = await store.AdmitAsync(Actor(ctx), request, key, ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<GateTicket>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);
        gate.MapGet("/events/{eventId:guid}/admissions", async (Guid eventId, IAdmissionStore store, HttpContext ctx, CancellationToken ct) =>
        { var r = await store.HistoryAsync(Actor(ctx), eventId, ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<IReadOnlyList<AdmissionEntry>>().ProducesProblem(403);
    }
    private static Guid Actor(HttpContext ctx) => Guid.Parse(ctx.User.FindFirstValue("sub")!);
}
