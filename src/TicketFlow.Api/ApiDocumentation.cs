using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace TicketFlow.Api;

internal static class ApiDocumentation
{
    private sealed record Operation(string Id, string Summary, string Description, int[] Errors);
    private static readonly Dictionary<string, Operation> Operations = new()
    {
        ["GET api/v1/event-cancellations"] = new("cancellableEvents", "List events managed by this account", "Current administrator, assigned venue manager or event organizer scope. Latest 200 published or cancelled events. Inspectors and customers receive no managed events.", []),
        ["GET api/v1/event-cancellations/{eventId}"] = new("eventCancellation", "Preview or monitor an event cancellation", "Current management scope required. Totals include prior refunds, grouped by currency. Bookings are paginated 100 at a time with zero-based offset. Completion means every booking was prepared and all paid amounts refunded. Retry states recover automatically. No real funds move.", [400, 404]),
        ["POST api/v1/event-cancellations/{eventId}"] = new("cancelEvent", "Cancel a future event and queue remaining refunds", "Requires a UUID Idempotency-Key and a 5–300 character reason. Current scoped manager, event organizer or administrator only. Published future events with no admission only. Atomically closes sales, payment commits and admission, and persists refund work. Existing full and seat refund identities are reused; only remaining paid seats get new refund intents. Retry the same key and reason after ambiguous responses. Returns 202; poll the Location. Simulated refunds only.", [400, 404, 409, 503]),
        ["GET api/v1/tickets/{id}/seats/{seatId}/download"] = new("downloadSeatTicket", "Download one seat ticket PDF", "Owner-only ready paid seat ticket, with its own signed TF2 QR. One bilingual PDF per seat. The order-level download contains one page per seat. Already admitted tickets remain readable but cannot admit again.", [404, 503]),
        ["POST api/v1/bookings/{orderId}/seats/{seatId}/cancel"] = new("cancelSeat", "Cancel one paid seat and simulate its refund", "Requires Idempotency-Key and a 5–300 character reason. Owner before event start or current scoped operator. Rejects admission of this seat or a legacy group admission. Immediately disables only this seat QR; releases its inventory only after durable simulated refund acknowledgement. Other seats remain usable. Retry the same intent/key; partial refunds never invoke the full-refund operation. Unpaid holds use whole-booking cancellation.", [400, 403, 404, 409, 503]),
        ["GET api/v1/bookings"] = new("myBookings", "List own bookings including cancellations", "Latest 100 bookings with authoritative cancellation eligibility and full-group refund state. Refunds are simulated; no real funds move.", []),
        ["GET api/v1/bookings/{orderId}"] = new("managedBooking", "Read an owned or assigned booking", "Owner, administrator, current venue manager or assigned event organizer. Inspectors cannot manage other customers. Unassigned identifiers return 404.", [404]),
        ["POST api/v1/bookings/{orderId}/cancel"] = new("cancelBooking", "Cancel a whole booking and simulate its full refund", "Non-zero UUID Idempotency-Key and reason (5–300 characters) required. Owners before event start; authorized operators may cancel later. Any admission permanently forbids cancellation, including administrators. Pending bookings cancel without a refund. Paid bookings enter RefundPending, disabling admission; seats release atomically only after simulated refund acknowledgement. A durable worker retries failures. Repeat requests never issue a second logical refund. After any individual cancellation, cancel remaining seats individually. No real funds.", [400, 403, 404, 409, 503]),
        ["GET api/v1/gate/events"] = new("gateEvents", "List assigned admission events", "Administrator or Inspector with current venue assignment. At most 200 published events. No financial or management access is granted to inspectors.", [403]),
        ["POST api/v1/gate/inspect"] = new("inspectAdmission", "Inspect a QR without admitting", "Select the intended event. A valid paid, worker-ready signed ticket returns Ready or AlreadyUsed. Preview does not reserve admission; confirm separately. Legacy group QRs require replacement (409). No raw QR is returned or stored.", [403, 404, 409, 503]),
        ["POST api/v1/gate/admit"] = new("admitTicket", "Record one-time seat admission", "Requires a non-zero UUID Idempotency-Key. SQL serializes admission/cancellation on the order. Each signed TF2 seat enters independently; legacy TF1 group codes return 409 ticket.upgrade_required. Admitted records one entry for the signed seat; AlreadyUsed refuses a second entry and includes the first time/operator. Replay confirms the same operator/request was already recorded, and must not admit again. Current permissions are checked transactionally. No offline admission.", [400, 403, 404, 409, 503]),
        ["GET api/v1/gate/events/{eventId}/admissions"] = new("admissionHistory", "Read recent admissions for an assigned event", "Latest 100 admissions, with seat identity, operator and UTC time; historical group records remain included. Requires current admission permission for this event.", [403]),
        ["POST api/v1/auth/register"] = new("register", "Create a customer account", "Returns an access token and sets the HttpOnly tf_refresh cookie. The legacy organizer flag is ignored; operational permissions require administrator approval.", [400, 409]),
        ["POST api/v1/auth/login"] = new("login", "Sign in", "Returns a short-lived JWT and a rotating HttpOnly refresh cookie. Tokens and cookies must never be logged.", [400, 401]),
        ["POST api/v1/auth/refresh"] = new("refresh", "Rotate the refresh session", "Requires the tf_refresh cookie and X-TicketFlow-Request: 1. A reused refresh token revokes its family. Browser clients must use the same origin; the cookie is HttpOnly, SameSite=Strict and Secure outside Development.", [400, 401]),
        ["POST api/v1/auth/logout"] = new("logout", "Revoke the refresh session", "Requires X-TicketFlow-Request: 1. Revokes the refresh session and deletes its cookie; existing access tokens expire normally.", [400]),
        ["GET api/v1/events"] = new("listEvents", "Search published events", "q is optional text. Follow nextCursor unchanged; null means the last page. Keyset pagination is ordered by event start and slug.", [400]),
        ["GET api/v1/events/{eventId}"] = new("getEvent", "Get a published event", "Send a previously returned ETag in If-None-Match. A matching tag returns 304 without a body; otherwise 200. Public cache lifetime is 30 seconds.", [404]),
        ["GET api/v1/events/{eventId}/seats"] = new("getSeats", "Get the current seat snapshot", "Prices use decimal amounts and ISO currency codes. Revisions are opaque strings; do not convert them to JavaScript numbers. Seat states: Available, Held, Sold. This snapshot is not cached by clients.", [404]),
        ["POST api/v1/events/{eventId}/holds"] = new("holdSeat", "Reserve a seat temporarily", "Requires a non-zero UUID Idempotency-Key. Retry the same logical request with the same key; use a new key for a new intent. Keys are customer-scoped; changing the request under a used key conflicts. The returned expiresAt is authoritative UTC.", [400, 404, 409, 503]),
        ["POST api/v1/events/{eventId}/group-holds"] = new("holdSeats", "Reserve a group of seats atomically", "Choose 1–10 distinct seats from one published event, all in one currency. All seats are reserved or none are. Total is calculated on the server; one order, payment and expiry cover the whole group. Reordered seat IDs are the same idempotent intent. Unavailable seats fail the whole request. Requires a non-zero UUID Idempotency-Key.", [400, 404, 409, 503]),
        ["GET api/v1/orders/{orderId}"] = new("getOrder", "Get your booking receipt", "Only the authenticated owner can read the order. Missing and other-owner resources both return 404.", [404]),
        ["POST api/v1/orders/{orderId}/payment"] = new("payOrder", "Confirm a simulated payment", "Requires a non-zero UUID Idempotency-Key. Reuse it when retrying this payment, independently of the hold key. No real money is charged. Worker delivery of QR/PDF/notification is asynchronous after payment.", [400, 404, 409, 503]),
        ["POST api/v1/organizer/events"] = new("createEvent", "Create your draft event", "Deprecated free-form creation. This route now returns 409 with event.hall_required. Use POST /api/v1/management/events with an assigned hall; old events remain readable and bookable.", [400, 409]),
        ["POST api/v1/organizer/events/{eventId}/publish"] = new("publishEvent", "Publish your draft event", "Organizer role and resource ownership required. Missing events return 404; another organizer's event returns 403.", [400, 404, 409]),
        ["POST api/v1/reports"] = new("createReport", "Queue your revenue CSV export", "Organizer role required. fromUtc is inclusive and untilUtc exclusive, at most 366 days. Returns 202 and Location for polling. Status values: Queued, Ready, Failed. Failed jobs include failure; only Ready jobs can be downloaded.", [400]),
        ["GET api/v1/reports/{id}"] = new("getReport", "Poll your export status", "Organizer role and job ownership required. Poll with a bounded delay. Missing and other-owner jobs return 404.", [404]),
        ["GET api/v1/reports/{id}/download"] = new("downloadReport", "Download your completed CSV", "Organizer role and job ownership required. Returns UTF-8 CSV as an attachment. Missing, other-owner and unfinished reports return 404. Currency totals are never merged across currencies.", [404]),
        ["GET api/v1/orders/{id}/details"] = new("getOrderDetails", "Get your checkout details", "Owner-only order, event, seat label and tier. Missing and other-owner orders return 404.", [404]),
        ["GET api/v1/tickets"] = new("listTickets", "List your paid tickets", "ready=false and qrPayload=null mean the durable worker projection is still pending. When ready, the same signed QR is used on screen and in the PDF. Keep it private.", []),
        ["GET api/v1/tickets/{id}/download"] = new("downloadTicket", "Download your bilingual ticket PDF", "Owner-only paid, worker-ready ticket. Arabic/English text and fonts are embedded. One page per seat, each with its own QR; A5, or A4 for exceptionally long labels. Event times are UTC. Missing, other-owner or not-ready tickets return 404; renderer contention/failure returns 503.", [404, 503]),
        ["GET api/v1/notifications"] = new("listNotifications", "List your internal notifications", "Owner-scoped delivery notifications from the worker. These are in-app messages, not emails.", []),
        ["GET api/v1/organizer/dashboard"] = new("getDashboard", "Get your organizer dashboard", "Organizer role required. Only your events, tier capacity/sales and currency-separated revenue totals are returned.", []),
        ["POST api/v1/organizer/tickets/validate"] = new("validateTicket", "Validate a signed ticket for your event", "Organizer role and event ownership required. Invalid signatures, missing tickets and other-owner events return 404. Validation does not mark admission or prevent reuse at the gate.", [400, 404]),
        ["GET api/v1/management/access"] = new("managementAccess", "Read your current management permissions", "Database-authoritative administrator, venue-manager and organizer capabilities.", [400, 403, 404, 409]),
        ["GET api/v1/management/users"] = new("managementUsers", "Find registered accounts", "Administrator only. Email substring search; at most 50 accounts.", [400, 403, 404, 409]),
        ["PUT api/v1/management/permissions"] = new("changePermission", "Approve or revoke an account permission", "Administrator only. Customer, Organizer, Inspector, VenueManager or Administrator. Changing permission removes scoped grants and revokes refresh sessions; self-demotion is rejected.", [400, 403, 404, 409]),
        ["GET api/v1/management/audit"] = new("managementAudit", "Read permission and venue audit history", "Administrator only. Most recent 100 records, with actor and UTC timestamp.", [400, 403, 404, 409]),
        ["GET api/v1/management/venues"] = new("listVenues", "List your assigned venues", "At most 200 venues. Managers and organizers see only matching scoped grants; administrators see all.", [400, 403, 404, 409]),
        ["POST api/v1/management/venues"] = new("createVenue", "Create a theatre or venue", "Administrator or approved venue manager. The creator receives a venue manager grant.", [400, 403, 404, 409]),
        ["PUT api/v1/management/venues/{venueId}"] = new("updateVenue", "Edit or archive a venue", "Administrator or scoped manager. Archival prevents new events without changing sold tickets.", [400, 403, 404, 409]),
        ["GET api/v1/management/venues/{venueId}/members"] = new("venueMembers", "Read venue assignments", "Administrator or scoped manager only; at most 200 assignments.", [400, 403, 404, 409]),
        ["PUT api/v1/management/venues/{venueId}/members"] = new("assignVenueMember", "Assign an approved account to a venue", "Scoped managers may assign approved organizers. Only administrators assign venue managers. Global approval does not grant access to every venue.", [400, 403, 404, 409]),
        ["DELETE api/v1/management/venues/{venueId}/members/{userId}"] = new("removeVenueMember", "Revoke a venue assignment", "Only administrators may remove manager grants; scoped managers may remove organizer grants. New event creation is blocked immediately.", [400, 403, 404, 409]),
        ["GET api/v1/management/venues/{venueId}/halls"] = new("listHalls", "Read hall layouts", "Assigned organizer, manager or administrator. At most 100 halls; rows A-Z and numbered seats.", [400, 403, 404, 409]),
        ["POST api/v1/management/venues/{venueId}/halls"] = new("createHall", "Create a reusable hall layout", "Scoped manager or administrator. 1-26 rows, 1-40 seats per row; generated unique seat labels.", [400, 403, 404, 409]),
        ["PUT api/v1/management/venues/{venueId}/halls/{hallId}"] = new("updateHall", "Revise or archive a hall", "Scoped manager or administrator. Supply the current revision; stale revisions return 409. Existing event seat snapshots remain unchanged.", [400, 403, 404, 409]),
        ["POST api/v1/management/events"] = new("createManagedEvent", "Create an event from an assigned hall", "Approved organizer with a current venue assignment. Requires current hall revision and non-overlapping UTC start/end interval, at most seven days. Drafts also reserve the hall. Copies seat layout transactionally and applies the supplied uniform price; publish separately.", [400, 403, 404, 409]),
        ["GET api/v1/system/time"] = new("getServerTime", "Get authoritative UTC time", "Use utcNow to estimate server-clock skew for reservation countdowns. This endpoint is public.", []),
    };

    public static void AddTicketFlowOpenApi(this IServiceCollection services) => services.AddOpenApi("v1", options =>
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
        options.ShouldInclude = description => description.RelativePath?.StartsWith("api/v1/", StringComparison.Ordinal) == true;
        options.AddSchemaTransformer((schema, context, _) =>
        {
            // These JSON DTOs always serialize their properties, including explicit nulls.
            if (context.JsonTypeInfo.Type.Namespace?.StartsWith("TicketFlow.", StringComparison.Ordinal) == true && schema.Properties is { Count: > 0 })
            {
                schema.Required = schema.Properties.Keys.ToHashSet(StringComparer.Ordinal);
                if (context.JsonTypeInfo.Type.Name is "BookingReceipt" or "TicketView") schema.Required.Remove("seats");
                if (context.JsonTypeInfo.Type.Name == "BookingManagement")
                { schema.Required.Remove("eventCancelled"); schema.Required.Remove("seatStatuses"); schema.Required.Remove("refundedAmount"); schema.Required.Remove("refundPendingAmount"); }
                if (context.JsonTypeInfo.Type.Name == "TicketView") schema.Required.Remove("seatTickets");
                if (context.JsonTypeInfo.Type.Name is "GateTicket" or "AdmissionEntry") schema.Required.Remove("seatId");
                if (context.JsonTypeInfo.Type.Name == "GroupHoldRequest" && schema.Properties["seatIds"] is OpenApiSchema selection)
                { selection.MinItems = 1; selection.MaxItems = 10; selection.UniqueItems = true; }
                if (context.JsonTypeInfo.Type.Name == "ManagementAccess") schema.Required.Remove("inspector");
                if (context.JsonTypeInfo.Type.Name == "RegisterRequest") schema.Required.Remove("organizer");
                if (context.JsonTypeInfo.Type.Name == "SeatView" && schema.Properties["status"] is OpenApiSchema state)
                    state.Enum = [JsonValue.Create("Available"), JsonValue.Create("Held"), JsonValue.Create("Sold")];
                if (context.JsonTypeInfo.Type.Name == "UserInfo" && schema.Properties["role"] is OpenApiSchema role)
                    role.Enum = [JsonValue.Create("Customer"), JsonValue.Create("Organizer")];
                // Web JSON accepts quoted numbers in requests, but responses always write numbers.
                // Keep input SeatDraft flexible and document the actual numeric response contract.
                if (context.JsonTypeInfo.Type.Name is "SeatView" or "BookingReceipt" or "TicketView" or "TierSales" or "RevenueTotal" or "SalesDay" or "HallView" or "BookedSeat" or "BookingManagement" or "CancellationView" or "SeatTicket" or "EventCancellationView" or "EventRefundBooking" or "EventRefundTotal")
                    foreach (var property in context.JsonTypeInfo.Properties)
                        if (property.PropertyType == typeof(decimal) || property.PropertyType == typeof(int))
                            schema.Properties[property.Name] = new OpenApiSchema
                            { Type = property.PropertyType == typeof(int) ? JsonSchemaType.Integer : JsonSchemaType.Number };
            }
            return Task.CompletedTask;
        });
        options.AddOperationTransformer(DescribeOperation);
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new() { Title = "TicketFlow API", Version = "1.0.0", Description = "Demo event ticketing API. All resource routes are explicitly versioned under /api/v1. Amounts are decimal numbers, timestamps ISO 8601 UTC, IDs UUIDs. Errors use application/problem+json; domain errors additionally carry code. Authenticate with a Bearer JWT, never with a token in a resource URL. Payments are simulated. See docs/API.md for the complete integration, versioning and SignalR guide." };
            document.Servers = [new() { Url = "/", Description = "Same origin (API or configured reverse proxy)" }];
            document.Components ??= new();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", Description = "Paste only the accessToken from login/register. No token is prefilled or persisted by the documentation UI." };
            foreach (var operation in document.Paths.Values.SelectMany(path => path.Operations!.Values))
                if (operation.Security?.Count > 0)
                    operation.Security = [new() { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
            return Task.CompletedTask;
        });
    });

    private static async Task DescribeOperation(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var key = context.Description.HttpMethod + " " + context.Description.RelativePath?.Replace(":guid", "", StringComparison.Ordinal).TrimEnd('/');
        if (!Operations.TryGetValue(key, out var description)) throw new InvalidOperationException("Undocumented API operation: " + key);
        operation.OperationId = description.Id;
        if (description.Id == "createEvent") operation.Deprecated = true;
        operation.Summary = description.Summary;
        operation.Description = description.Description;
        operation.Responses ??= new();
        operation.Parameters ??= [];
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var policies = metadata.OfType<IAuthorizeData>().ToArray();
        var errors = description.Errors.ToHashSet();
        if (policies.Length > 0)
        {
            operation.Security = [new()]; // Resolved against the finished document below.
            errors.Add(401);
            if (policies.Any(policy => policy.Policy == "Organizer")) errors.Add(403);
        }
        if (metadata.OfType<EnableRateLimitingAttribute>().Any()) errors.Add(429);
        if (description.Id == "logout")
        {
            operation.Responses.Remove("200");
            operation.Responses["204"] = new OpenApiResponse { Description = "Session revoked; no body." };
        }
        var problem = await context.GetOrCreateSchemaAsync(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), cancellationToken: ct);
        foreach (var status in errors)
        {
            // Keep validation-problem schemas already declared by the endpoint.
            if (!operation.Responses.ContainsKey(status.ToString()))
                operation.Responses[status.ToString()] = new OpenApiResponse
                {
                    Description = status switch { 401 => "Missing, invalid or expired access token/session.", 403 => "Organizer role or resource ownership required.", 404 => "Missing, inaccessible or not-ready resource.", 409 => "State or idempotency conflict.", 429 => "Rate limit exceeded; retry after 60 seconds.", 503 => "Temporarily unavailable; retry the same logical request safely.", _ => "Invalid request." },
                    Content = new Dictionary<string, OpenApiMediaType> { ["application/problem+json"] = new() { Schema = problem } },
                };
        }
        if (description.Id is "holdSeat" or "holdSeats" or "payOrder" or "admitTicket" or "cancelBooking" or "cancelSeat" or "cancelEvent")
            Header(operation, "Idempotency-Key", true, "Non-zero UUID. Stable across retries of one logical operation.", "uuid", "11111111-2222-4333-8444-555555555555");
        if (description.Id is "refresh" or "logout") Header(operation, "X-TicketFlow-Request", true, "Same-origin CSRF header; value must be 1.", null, "1");
        if (description.Id == "getEvent") Header(operation, "If-None-Match", false, "Previously returned ETag, or *.", null, "\"previous-etag\"");
        Header(operation, "X-Correlation-ID", false, "Optional 1–64 ASCII letters/digits/hyphens. Invalid values are replaced; the response echoes the effective ID.", null, "docs-example-1");
        foreach (var (status, response) in operation.Responses)
        {
            if (response is not OpenApiResponse concrete) continue;
            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concrete.Headers["X-Correlation-ID"] = ResponseHeader("Effective correlation ID for support/tracing.");
            if (status == "429") concrete.Headers["Retry-After"] = ResponseHeader("Seconds to wait; currently 60.");
            if (status is "201" or "202") concrete.Headers["Location"] = ResponseHeader("Resource/status URL.");
            if (description.Id == "getEvent" && status is "200" or "304") concrete.Headers["ETag"] = ResponseHeader("Entity tag for conditional reads.");
            if (description.Id is "downloadTicket" or "downloadSeatTicket" or "downloadReport" && status == "200")
            {
                concrete.Headers["Content-Disposition"] = ResponseHeader("Attachment filename.");
                concrete.Content = new Dictionary<string, OpenApiMediaType>
                {
                    [description.Id != "downloadReport" ? "application/pdf" : "text/csv"] = new()
                    { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } },
                };
            }
        }
        ApiExamples.Apply(operation, description.Id);
    }

    private static OpenApiHeader ResponseHeader(string description) => new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
    private static void Header(OpenApiOperation operation, string name, bool required, string description, string? format, string example) => operation.Parameters!.Add(new OpenApiParameter
    {
        Name = name,
        In = ParameterLocation.Header,
        Required = required,
        Description = description,
        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = format },
        Example = JsonValue.Create(example),
    });
}
