using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Organizing;
using TicketFlow.Application.Reporting;
using TicketFlow.Application.Security;
using TicketFlow.Domain.Common;

namespace TicketFlow.Api;

internal static class ApiEndpoints
{
    private const string RefreshCookie = "tf_refresh";
    private const string AuthPath = "/api/v1/auth";
    public sealed record HoldRequest(Guid SeatId);
    public sealed record GroupHoldRequest(IReadOnlyList<Guid>? SeatIds);

    public static void MapTicketFlow(this WebApplication app)
    {
        app.MapExperience();
        app.MapManagement();
        app.MapAdmission();
        app.MapCancellations();
        app.MapEventCancellations();
        var auth = app.MapGroup(AuthPath).RequireRateLimiting("login").WithTags("Authentication");
        auth.MapPost("/register", async (RegisterRequest request, IIdentityStore store, HttpContext context, CancellationToken ct) =>
        {
            var errors = IdentityValidation.Registration(request);
            if (errors.Count != 0) return Results.ValidationProblem(errors);
            return AuthResult(await store.RegisterAsync(request, ct), context, app.Environment);
        }).Produces<AuthResponse>().ProducesValidationProblem().ProducesProblem(409);
        auth.MapPost("/login", async (LoginRequest request, IIdentityStore store, HttpContext context, CancellationToken ct) =>
        {
            var errors = IdentityValidation.Login(request);
            if (errors.Count != 0) return Results.ValidationProblem(errors);
            return AuthResult(await store.LoginAsync(request, ct), context, app.Environment);
        }).Produces<AuthResponse>().ProducesValidationProblem().ProducesProblem(401);
        auth.MapPost("/refresh", async (IIdentityStore store, HttpContext context, CancellationToken ct) =>
        {
            if (context.Request.Headers["X-TicketFlow-Request"] != "1") return Results.Problem(statusCode: 400, title: "Refresh requires the same-origin request header.");
            return AuthResult(await store.RefreshAsync(context.Request.Cookies[RefreshCookie] ?? string.Empty, ct), context, app.Environment);
        }).Produces<AuthResponse>().ProducesProblem(401);
        auth.MapPost("/logout", async (IIdentityStore store, HttpContext context, CancellationToken ct) =>
        {
            if (context.Request.Headers["X-TicketFlow-Request"] != "1") return Results.Problem(statusCode: 400, title: "Logout requires the same-origin request header.");
            await store.RevokeAsync(context.Request.Cookies[RefreshCookie] ?? string.Empty, ct);
            context.Response.Cookies.Delete(RefreshCookie, Cookie(context, app.Environment));
            context.Response.Headers.CacheControl = "no-store";
            return Results.NoContent();
        });

        var events = app.MapGroup("/api/v1/events").WithTags("Events");
        events.MapGet("", async (string? q, string? cursor, IEventDiscovery discovery, CancellationToken ct) =>
        {
            var result = await discovery.SearchAsync(q, cursor, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error!);
        }).Produces<EventPage>().ProducesProblem(400);
        events.MapGet("/{eventId:guid}", async (Guid eventId, IEventCatalog catalog, HttpContext context, CancellationToken ct) =>
        {
            var result = await catalog.FindAsync(eventId, ct);
            if (result is null) return Results.Problem(statusCode: 404, title: "Event not found.");
            var etag = '"' + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(result))) + '"';
            context.Response.Headers.ETag = etag;
            context.Response.Headers.CacheControl = "public, max-age=30";
            if (context.Request.GetTypedHeaders().IfNoneMatch?.Any(tag => tag.Tag.Value == etag || tag.Tag.Value == "*") == true)
                return Results.StatusCode(StatusCodes.Status304NotModified);
            return Results.Ok(result);
        }).Produces<EventDetails>().Produces(304).ProducesProblem(404);
        events.MapGet("/{eventId:guid}/seats", async (Guid eventId, IEventCatalog catalog, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await catalog.SeatsAsync(eventId, ct);
            return result is null ? Results.Problem(statusCode: 404, title: "Event not found.") : Results.Ok(result);
        }).Produces<SeatMap>().ProducesProblem(404);
        events.MapPost("/{eventId:guid}/holds", async (Guid eventId, HoldRequest request, BookingService booking, HttpContext context, CancellationToken ct) =>
        {
            var result = await booking.HoldAsync(eventId, request.SeatId, UserId(context.User), context.Request.Headers["Idempotency-Key"].ToString(), ct);
            return result.IsSuccess ? Results.Created("/api/v1/orders/" + result.Value.OrderId, result.Value) : Failure(result.Error!);
        }).RequireAuthorization().RequireRateLimiting("booking").Produces<BookingReceipt>(201).ProducesProblem(409).ProducesProblem(400);

        events.MapPost("/{eventId:guid}/group-holds", async (Guid eventId, GroupHoldRequest request, BookingService booking, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await booking.HoldGroupAsync(eventId, request.SeatIds, UserId(context.User), context.Request.Headers["Idempotency-Key"].ToString(), ct);
            return result.IsSuccess ? Results.Created("/api/v1/orders/" + result.Value.OrderId, result.Value) : Failure(result.Error!);
        }).RequireAuthorization().RequireRateLimiting("booking").Produces<BookingReceipt>(201).ProducesProblem(409).ProducesProblem(400);

        var orders = app.MapGroup("/api/v1/orders").WithTags("Orders").RequireAuthorization();
        orders.MapGet("/{orderId:guid}", async (Guid orderId, IBookingStore store, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await store.GetOrderAsync(new OrderId(orderId), new CustomerId(UserId(context.User)), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error!);
        }).Produces<BookingReceipt>().ProducesProblem(404);
        orders.MapPost("/{orderId:guid}/payment", async (Guid orderId, BookingService booking, HttpContext context, CancellationToken ct) =>
        {
            var result = await booking.PayAsync(orderId, UserId(context.User), context.Request.Headers["Idempotency-Key"].ToString(), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error!);
        }).RequireRateLimiting("booking").Produces<BookingReceipt>().ProducesProblem(409).ProducesProblem(404);

        var organizer = app.MapGroup("/api/v1/organizer/events").RequireAuthorization("Organizer").WithTags("Organizer");
        var reports = app.MapGroup("/api/v1/reports").RequireAuthorization("Organizer").RequireRateLimiting("booking").WithTags("Reports");
        reports.MapPost("", async (ExportRequest request, IReportStore store, HttpContext context, CancellationToken ct) =>
        {
            var result = await store.EnqueueAsync(UserId(context.User), request, ct);
            return result.IsSuccess ? Results.Accepted("/api/v1/reports/" + result.Value.Id, result.Value) : Failure(result.Error!);
        }).Produces<ExportStatus>(202).ProducesProblem(400);
        reports.MapGet("/{id:guid}", async (Guid id, IReportStore store, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var status = await store.StatusAsync(id, UserId(context.User), ct);
            return status is null ? Results.Problem(statusCode: 404, title: "Report not found.") : Results.Ok(status);
        }).Produces<ExportStatus>().ProducesProblem(404);
        reports.MapGet("/{id:guid}/download", async (Guid id, IReportStore store, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var csv = await store.DownloadAsync(id, UserId(context.User), ct);
            return csv is null ? Results.Problem(statusCode: 404, title: "No completed report is available.")
                : Results.File(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", "ticketflow-revenue-" + id + ".csv");
        }).Produces(200, contentType: "text/csv").ProducesProblem(404);
        // Keep a clear migration response for existing clients; no free-form venue bypass remains.
        organizer.MapPost("", (EventDraft draft) => Results.Problem(statusCode: 409,
            title: "Choose an assigned hall and use POST /api/v1/management/events.", type: "urn:ticketflow:problem:event.hall_required"))
            .Produces<EventDetails>(201).ProducesProblem(400).ProducesProblem(409);
        organizer.MapPost("/{eventId:guid}/publish", async (Guid eventId, IOrganizerStore store, IAuthorizationService authorization, HttpContext context, CancellationToken ct) =>
        {
            var resource = await store.OwnerAsync(eventId, ct);
            if (resource is null) return Results.Problem(statusCode: 404, title: "Event not found.");
            if (!(await authorization.AuthorizeAsync(context.User, resource, new OwnEventRequirement())).Succeeded) return Results.Forbid();
            var result = await store.PublishAsync(eventId, UserId(context.User), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error!);
        }).Produces<EventDetails>().ProducesProblem(403).ProducesProblem(409);
    }

    private static IResult AuthResult(Result<AuthSession> result, HttpContext context, IHostEnvironment environment)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!result.IsSuccess)
        {
            if (result.Error!.Code.StartsWith("auth.refresh", StringComparison.Ordinal)) context.Response.Cookies.Delete(RefreshCookie, Cookie(context, environment));
            return Failure(result.Error!);
        }
        var session = result.Value;
        var cookie = Cookie(context, environment);
        cookie.Expires = session.RefreshExpiresAt;
        context.Response.Cookies.Append(RefreshCookie, session.RefreshToken, cookie);
        return Results.Ok(new AuthResponse(session.AccessToken, session.ExpiresAt, session.User));
    }

    private static CookieOptions Cookie(HttpContext context, IHostEnvironment environment) => new()
    {
        HttpOnly = true,
        Secure = !environment.IsDevelopment() || context.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = AuthPath,
        IsEssential = true,
    };

    private static Guid UserId(ClaimsPrincipal user) => Guid.Parse(user.FindFirst("sub")!.Value);

    internal static IResult Failure(Error error)
    {
        var status = error.Code.EndsWith("not_found", StringComparison.Ordinal) ? 404
            : error.Code.EndsWith("forbidden", StringComparison.Ordinal) ? 403
            : error.Code is "auth.credentials" or "auth.refresh_invalid" or "auth.refresh_reused" ? 401
            : error.Code is "cancellation.busy" or "gate.busy" or "booking.busy" or "booking.unavailable" or "payment.unavailable" ? 503
            : error.Code.EndsWith("validation", StringComparison.Ordinal) || error.Code.StartsWith("money.", StringComparison.Ordinal)
                || error.Code is "event.details" or "event.slug" or "event.past" or "seat.details" ? 400 : 409;
        return Results.Problem(statusCode: status, title: error.Message, type: "urn:ticketflow:problem:" + error.Code,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
