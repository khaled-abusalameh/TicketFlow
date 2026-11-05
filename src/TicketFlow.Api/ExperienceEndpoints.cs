using System.Security.Claims;
using TicketFlow.Application.Experience;

namespace TicketFlow.Api;

internal static class ExperienceEndpoints
{
    private sealed record TicketCode(string Code);
    internal static void MapExperience(this WebApplication app)
    {
        var account = app.MapGroup("/api/v1").RequireAuthorization().WithTags("Account");
        account.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        account.MapGet("/orders/{id:guid}/details", async (Guid id, IExperienceStore store, ClaimsPrincipal user, CancellationToken ct) =>
            await store.OrderAsync(id, Id(user), ct) is { } result ? Results.Ok(result) : Results.Problem(statusCode: 404, title: "Order not found.")).Produces<OrderDetails>().ProducesProblem(404);
        account.MapGet("/tickets", async (IExperienceStore store, ClaimsPrincipal user, CancellationToken ct) => Results.Ok(await store.TicketsAsync(Id(user), ct))).Produces<IReadOnlyList<TicketView>>();
        account.MapGet("/tickets/{id:guid}/download", async (Guid id, IExperienceStore store, TicketPdfRenderer renderer, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var ticket = await store.ReadyTicketAsync(id, Id(user), ct);
            if (ticket is null) return Results.Problem(statusCode: 404, title: "Ticket is not ready or not found.");
            try { return Results.File(await renderer.RenderAsync(ticket, ct), "application/pdf", "ticket-" + id + ".pdf"); }
            catch (Exception error) when (error is Microsoft.Playwright.PlaywrightException or TimeoutException or System.ComponentModel.Win32Exception)
            { return Results.Problem(statusCode: 503, title: "Ticket PDF is temporarily unavailable. Please try again."); }
        }).RequireRateLimiting("booking").Produces(200, contentType: "application/pdf").ProducesProblem(404).ProducesProblem(503);
        account.MapGet("/tickets/{id:guid}/seats/{seatId:guid}/download", async (Guid id, Guid seatId, IExperienceStore store, TicketPdfRenderer renderer, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var booking = await store.ReadyTicketAsync(id, Id(user), ct);
            var seat = booking?.SeatTickets.SingleOrDefault(s => s.SeatId == seatId);
            if (booking is null || seat is null) return Results.Problem(statusCode: 404, title: "Seat ticket is not ready or not found.");
            try { return Results.File(await renderer.RenderAsync(TicketPdfRenderer.ForSeat(booking, seat), ct), "application/pdf", $"ticket-{id}-{seatId}.pdf"); }
            catch (Exception error) when (error is Microsoft.Playwright.PlaywrightException or TimeoutException or System.ComponentModel.Win32Exception)
            { return Results.Problem(statusCode: 503, title: "Ticket PDF is temporarily unavailable. Please try again."); }
        }).RequireRateLimiting("booking").Produces(200, contentType: "application/pdf").ProducesProblem(404).ProducesProblem(503);
        account.MapGet("/notifications", async (IExperienceStore store, ClaimsPrincipal user, CancellationToken ct) => Results.Ok(await store.NotificationsAsync(Id(user), ct))).Produces<IReadOnlyList<NotificationView>>();
        account.MapGet("/organizer/dashboard", async (IExperienceStore store, ClaimsPrincipal user, CancellationToken ct) => Results.Ok(await store.DashboardAsync(Id(user), ct))).RequireAuthorization("Organizer").Produces<Dashboard>();
        account.MapPost("/organizer/tickets/validate", async (TicketCode request, IExperienceStore store, ClaimsPrincipal user, CancellationToken ct) =>
            request.Code is not null && await store.ValidateTicketAsync(request.Code, Id(user), ct) is { } ticket
                ? Results.Ok(ticket) : Results.Problem(statusCode: 404, title: "No valid ticket for your event was found.")).RequireAuthorization("Organizer").RequireRateLimiting("booking").Produces<TicketView>().ProducesProblem(404);
    }
    private static Guid Id(ClaimsPrincipal user) => Guid.Parse(user.FindFirst("sub")!.Value);
}

