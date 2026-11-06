using System.Security.Claims;
using TicketFlow.Application.Cancellations;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Cancellations;
namespace TicketFlow.Api;

internal static class CancellationEndpoints
{
    public static void MapCancellations(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/bookings").RequireAuthorization().RequireRateLimiting("booking").WithTags("Cancellations");
        group.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        group.MapGet("", async (ICancellationStore store, HttpContext ctx, CancellationToken ct) => Results.Ok(await store.MineAsync(Actor(ctx), ct))).Produces<IReadOnlyList<BookingManagement>>();
        group.MapGet("/{orderId:guid}", async (Guid orderId, ICancellationStore store, HttpContext ctx, CancellationToken ct) =>
        { var r = await store.GetAsync(Actor(ctx), orderId, ct); return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!); }).Produces<BookingManagement>().ProducesProblem(404);
        group.MapPost("/{orderId:guid}/seats/{seatId:guid}/cancel", async (Guid orderId, Guid seatId, CancellationRequest request, ICancellationStore store, RefundProcessor refunds, HttpContext ctx, CancellationToken ct) =>
        {
            Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key);
            var actor = Actor(ctx); var r = await store.RequestSeatAsync(actor, orderId, seatId, key, request.Reason, ct);
            if (!r.IsSuccess) return ApiEndpoints.Failure(r.Error!);
            await refunds.ProcessSeatAsync(new OrderId(orderId), new SeatId(seatId), ct);
            r = await store.GetAsync(actor, orderId, ct);
            return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!);
        }).Produces<BookingManagement>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);
        group.MapPost("/{orderId:guid}/cancel", async (Guid orderId, CancellationRequest request, ICancellationStore store, RefundProcessor refunds, HttpContext ctx, CancellationToken ct) =>
        {
            Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key);
            var actor = Actor(ctx); var r = await store.RequestAsync(actor, orderId, key, request.Reason, ct);
            if (!r.IsSuccess) return ApiEndpoints.Failure(r.Error!);
            await refunds.ProcessAsync(new OrderId(orderId), ct);
            r = await store.GetAsync(actor, orderId, ct);
            return r.IsSuccess ? Results.Ok(r.Value) : ApiEndpoints.Failure(r.Error!);
        }).Produces<BookingManagement>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);
    }
    private static Guid Actor(HttpContext ctx) => Guid.Parse(ctx.User.FindFirstValue("sub")!);
}
