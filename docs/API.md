# TicketFlow API v1

## Interactive reference

Start the configured API using the [native Windows runbook](LOCAL_WINDOWS.md), then open **<http://127.0.0.1:5057/scalar/v1>**. The live document is <http://127.0.0.1:5057/openapi/v1.json>; the reviewed snapshot is [api/openapi.v1.json](api/openapi.v1.json).

Scalar and the OpenAPI route are mapped only in **Development**. A fully configured Production host returns 404 for both. Compose runs Production, so its proxy does not expose the reference. The Scalar JavaScript is served locally from the pinned package, CDN fonts are disabled, and authentication persistence is not enabled. No signing secret or real access token is embedded in the document. Examples use synthetic data and invalid placeholder tokens/QR signatures.

In Scalar, execute **Authentication → Sign in** (or register a demo account), copy the returned `accessToken`, and paste only that value in **Authentication → Bearer Token**. Then use **Test Request** on a protected operation. Do not include the `Bearer ` prefix in that field. For refresh/logout, send `X-TicketFlow-Request: 1`; the browser supplies the HttpOnly cookie on the same origin. Access tokens remain in memory in the Angular app. Organizer access requires administrator approval and venue assignment. Payment success remains simulated, not a real payment-provider integration.

## Routes and successful responses

All paths below are relative to `/api/v1`. Anonymous resource routes do not need a token; customer routes also accept an organizer acting as a buyer. The interactive specification includes request bodies, required headers, examples, error responses and per-operation JWT requirements.

| Method and route | Access | Success |
| --- | --- | --- |
| `GET /system/time` | Public | 200 UTC clock |
| `POST /auth/register` | Public, rate limited | 200 access token + refresh cookie |
| `POST /auth/login` | Public, rate limited | 200 access token + refresh cookie |
| `POST /auth/refresh` | Refresh cookie + CSRF header | 200 rotated session |
| `POST /auth/logout` | CSRF header; cookie if present | 204 |
| `GET /events?q=&cursor=` | Public | 200 page of published future events |
| `GET /events/{eventId}` | Public | 200 event, or 304 for matching ETag |
| `GET /events/{eventId}/seats` | Public | 200 live snapshot |
| `POST /events/{eventId}/holds` | Authenticated | 201 booking + Location |
| `GET /orders/{orderId}` | Order owner | 200 booking receipt |
| `GET /orders/{id}/details` | Order owner | 200 checkout details |
| `POST /orders/{orderId}/payment` | Order owner | 200 simulated payment receipt |
| `GET /bookings` | Authenticated | 200 own latest 100 bookings, including cancellations |
| `GET /bookings/{orderId}` | Owner or current scoped operator | 200 current cancellation eligibility and receipt |
| `POST /bookings/{orderId}/cancel` | Owner before event start, or scoped operator; never admitted | 200 Cancelled or RefundPending; simulated full-group refund |
| `GET /tickets` | Authenticated | 200 own tickets |
| `GET /tickets/{id}/download` | Paid, ready ticket owner | 200 `application/pdf` attachment |
| `GET /notifications` | Authenticated | 200 own in-app notifications |
| `POST /organizer/events` | Approved organizer | Deprecated: 409 hall-required; migrate to management/events |
| `POST /organizer/events/{eventId}/publish` | Organizer owning event | 200 published event |
| `GET /organizer/dashboard` | Organizer | 200 own event/tier/revenue data |
| `POST /organizer/tickets/validate` | Organizer owning event | 200 valid signed ticket; does not mark admission |
| `POST /reports` | Organizer | 202 job + Location |
| `GET /reports/{id}` | Organizer owning job | 200 job status |
| `GET /reports/{id}/download` | Organizer owning ready job | 200 UTF-8 `text/csv` attachment |

IDs are UUID strings. Timestamps are ISO 8601 UTC. Monetary response amounts are JSON numbers with a separate currency code; do not combine currencies or rely on binary floating-point arithmetic for accounting. Amounts are 0–1,000,000 inclusive; supported currencies are JOD (3 fractional digits), USD and EUR (2), normalized to uppercase. Revisions are opaque rowversion strings. The generated input model preserves the server's acceptance of quoted numbers, while output models correctly describe numeric JSON responses.

Search returns up to 20 items. `q` accepts at most 100 characters; pass `nextCursor` unchanged (at most 512 characters) and stop when it is null. Do not construct or decode cursors as a public contract. Results sort by start time and slug. Event responses return `ETag`; send it in `If-None-Match` and retain the existing body when receiving 304. A seat snapshot is not cacheable in the browser. Account/order reads and file downloads use `Cache-Control: no-store`.

## Booking and retries

Hold and payment POSTs each require a non-zero UUID `Idempotency-Key`. Generate one key for each logical intent and reuse that key on retries; use a separate key for the payment. Reusing a key with a different hold request returns a conflict. `expiresAt` is server-authoritative: synchronize countdowns with `/system/time`, and still handle expiry/conflict responses.

An administrator must approve the organizer and a venue manager must assign a hall before event creation. See [venue management](VENUE_MANAGEMENT.md). After login, use the returned `$auth` object in this native example; do not print its token. The hall must be active and its interval available:

```powershell
$base = 'http://127.0.0.1:5057/api/v1'
$suffix = [guid]::NewGuid().ToString('N')
$headers = @{ Authorization="Bearer $($auth.accessToken)" }
$venues = Invoke-RestMethod "$base/management/venues" -Headers $headers
$venue = $venues | Where-Object active | Select-Object -First 1
if (!$venue) { throw 'Ask the venue manager for an assignment first.' }
$hall = Invoke-RestMethod "$base/management/venues/$($venue.id)/halls" -Headers $headers | Where-Object active | Select-Object -First 1
if (!$hall) { throw 'Ask the venue manager to create an active hall.' }
$start = [DateTimeOffset]::UtcNow.AddDays(14)
$event = Invoke-RestMethod "$base/management/events" -Method Post -Headers $headers -ContentType application/json -Body (@{
    hallId=$hall.id; hallRevision=$hall.revision; slug="docs-$suffix"; title='API Demo / تجربة'
    startsAt=$start.ToString('O'); endsAt=$start.AddHours(2).ToString('O'); amount=35; currency='JOD'
} | ConvertTo-Json)
Invoke-RestMethod "$base/organizer/events/$($event.id)/publish" -Method Post -Headers $headers | Out-Null
$map = Invoke-RestMethod "$base/events/$($event.id)/seats"
$headers['Idempotency-Key'] = [guid]::NewGuid().ToString()
$hold = Invoke-RestMethod "$base/events/$($event.id)/holds" -Method Post -Headers $headers -ContentType application/json -Body (@{seatId=$map.seats[0].id} | ConvertTo-Json)
$headers['Idempotency-Key'] = [guid]::NewGuid().ToString()
$paid = Invoke-RestMethod "$base/orders/$($hold.orderId)/payment" -Method Post -Headers $headers
$tickets = Invoke-RestMethod "$base/tickets" -Headers $headers
# The worker is asynchronous. Re-read until this order has ready=true before downloading.
$tickets | Select-Object orderId,ready
# Once ready, keep the private ticket on E: (never commit a real QR).
# Invoke-WebRequest "$base/tickets/$($hold.orderId)/download" -Headers $headers -OutFile E:\TicketFlow\work\my-ticket.pdf
```

`Paid` does not immediately imply a ready PDF. Poll tickets with a bounded delay until `ready=true`; `qrPayload=null` is normal while the worker is pending. PDF download returns 404 until ready and 503 if its renderer is temporarily unavailable. The same owner-signed QR is used in the downloaded [bilingual PDF](TICKET_PDF.md) and on screen. Missing/other-owner resources intentionally share 404 responses.

Report creation accepts an inclusive `fromUtc`, exclusive `untilUtc`, and a range of at most 366 days. Poll the returned Location with a bounded delay (for example two seconds). Actual job states are **Queued**, **Ready**, **Failed**; only Ready downloads. Inspect `failure` for a failed job. A report CSV preserves currency separation. PDF/CSV responses include `Content-Disposition`; generated functions return `Blob`, not JSON.

## Management permissions

The 14 `/management` operations provide current access, account approval, audit, venue/hall creation and updates, scoped assignments and hall-based event creation. All require authentication and enforce current SQL permissions, including when an old JWT still contains Organizer. Public registration ignores the legacy organizer flag. See [operation details and migration notes](VENUE_MANAGEMENT.md#api-and-client-migration).

## Errors, sessions and rate limits

Errors use `application/problem+json`. Domain failures carry a stable `code` and a `type` such as `urn:ticketflow:problem:booking.validation`; form validation adds `errors` keyed by field. Do not branch on human-readable `title`. Handle 400 invalid input, 401 invalid/expired credentials, 403 organizer/ownership denial, 404 absent/inaccessible/not-ready data, 409 state/idempotency conflicts, 429 throttling and 503 transient failures. Unexpected server faults return 500. Bodyless 204/304 responses are not JSON errors.

Each response includes an effective `X-Correlation-ID`. Clients may propose 1–64 ASCII letters/digits/hyphens; invalid values are replaced. Use the ID for tracing without recording tokens, cookies or QR values.

Authentication routes allow 10 attempts/minute per IP. Booking, payment, ticket PDF/validation and report routes allow 30/minute per authenticated subject. A 429 response includes `Retry-After: 60`. The generated client does not automatically retry payments; UI/session code preserves the caller's idempotency key. Refresh rotation is single-flight in Angular; concurrent 401s share one refresh and retry their original request once. Reused refresh tokens invalidate the session family. Logout revokes the refresh session; an already issued access token expires normally.

## SignalR contract (outside OpenAPI)

Connect to `/hubs/seats` with the SignalR client's `accessTokenFactory`. JWT query-string transport is accepted only on that hub path when the browser transport requires it; never place tokens in REST URLs. `JoinEvent(eventId)` returns the current `SeatMap` and replaces the connection's previous event group. Receive `SeatChanged` messages with `{ eventId, seat, serverTime }`, where `seat` uses the same shape as the REST snapshot. Merge by revision to reject stale notifications. Reconnect and rejoin to obtain a fresh snapshot; connections close when authentication expires. OpenAPI covers the 46 HTTP operations, not the SignalR transport protocol.

## Generate and review contracts

The server is authoritative. [ApiDocumentation.cs](../src/TicketFlow.Api/ApiDocumentation.cs) describes operations/security/headers, [ApiExamples.cs](../src/TicketFlow.Api/ApiExamples.cs) supplies safe examples, and existing endpoint `.Produces` metadata supplies typed bodies. A newly added v1 operation without documentation fails document generation. The snapshot is canonicalized from the real configured API in a test host; it does not query SQL, connect to Redis, or require persistent JWT secrets.

```powershell
Set-Location E:\TicketFlow\repo
. E:\TicketFlow\work\env.ps1
dotnet build -c Debug
$env:OPENAPI_OUTPUT='E:\TicketFlow\repo\docs\api\openapi.v1.json'
dotnet test tests/TicketFlow.IntegrationTests -c Debug --no-build --filter FullyQualifiedName~OpenApiDocumentationTests
Remove-Item Env:OPENAPI_OUTPUT
Set-Location web
npm ci
npm run api:generate
# Review the specification/client diff, then commit it together with the server change.
npm run api:check
```

`api:check` deliberately fails while reviewed generated changes are still uncommitted. Files under `web/src/app/generated` are produced by pinned **ng-openapi-gen 1.1.0** and are never hand-edited. The Angular `Api` adapter, Session and download flows call generated functions; UI aliases re-export generated models. The adapter retains JWT/correlation interceptors, refresh behavior and SSR origin configuration. Generated code is type-checked/built and checked for drift, rather than manually reformatted or lint-fixed.

## Versioning and CI compatibility

The current supported API is explicitly URL-versioned at `/api/v1`, with document version `1.0.0`; no unversioned alias or version-negotiation header is supported. Additive compatible changes stay in v1. A breaking change requires a separately documented version such as `/api/v2` while preserving existing v1 consumers; changing only `info.version` is not versioning. There is no published v2 or deprecation date yet.

CI enforces three distinct checks:

1. **Server → spec:** Verify generates the full live contract during backend tests and rejects any difference from the committed snapshot.
2. **Spec → Angular:** API contract regenerates the client and rejects modified, missing or new untracked generated files.
3. **Compatibility:** checksum-pinned **oasdiff 1.35.0** compares against the PR base commit or the pre-push SHA. A first push to a new branch uses its merge base with the repository's default branch. WARN/ERR breaking findings fail CI; external references are disabled. No ignore list or automatic baseline refresh hides changes. The first-ever spec can bootstrap only when the verified base commit has no spec. Self-tests always prove removal of an operation, addition of a required header and response type changes are rejected.

To run the semantic guard locally after installing the matching release under E: and verifying its published checksum:

```powershell
$env:OASDIFF='E:\TicketFlow\tooling\oasdiff-1.35.0\oasdiff.exe'
$env:CONTRACT_BASE='<40-character base commit SHA>'
node scripts/check-api-compatibility.mjs --self-test
node scripts/check-api-compatibility.mjs
```

Mutated test documents and comparison inputs stay in ignored `artifacts/api-contract`. Unknown/unavailable baseline commits fail instead of silently passing. Tooling checks HTTP contract compatibility; behavioral changes still need domain/integration tests and review. Production remains a simulated-payment demonstration, not a production-readiness certification.

## Multi-seat reservations

Use `POST /api/v1/events/{eventId}/group-holds` with `seatIds` (1–10 distinct IDs) and the normal UUID `Idempotency-Key`. The same set replays regardless of ordering; one unavailable seat rejects the whole group. Receipt `amount` is the sum and `seats` contains all lines. Legacy `seatId`/`holdId` identify only the primary line. [Group behavior and migration guide](GROUP_BOOKINGS.md).

## Gate admission

Four authenticated `/gate` operations support assigned event discovery, QR preview, atomic admission and recent history. Inspect `GateTicket.status`: `Admitted` is a new successful entry; `AlreadyUsed` and `Replay` must not admit again even though the typed response is HTTP 200. [Authorization, idempotency and response semantics](TICKET_ADMISSION.md).

## Cancellation contract

The current snapshot documents 49 operations. [Cancellation policy and recovery](CANCELLATIONS.md) defines the owner/operator scopes, mandatory reason and idempotency header. A 200 response with RefundPending is accepted work, not refund confirmation. Every admitted order is ineligible, including administrator requests. All payment/refund behavior remains simulated.

## Independent seat tickets

`TicketView.seatTickets` provides each seat ID, immutable label/tier/price, readiness, QR and nullable `admittedAt`. The parent `qrPayload` is null for groups; a single-seat parent exposes its seat QR for compatibility. Download one seat with `GET /api/v1/tickets/{orderId}/seats/{seatId}/download`, or all pages through the existing order download. Gate responses/history include optional `seatId`. Legacy group codes return 409 `ticket.upgrade_required`. [Compatibility and rollout](INDEPENDENT_TICKETS.md).

## Individual cancellation

`POST /api/v1/bookings/{orderId}/seats/{seatId}/cancel` requires a stable UUID Idempotency-Key and reason, with the same owner/scoped operator permissions as whole cancellation. Only the target seat must be unused. `seatStatuses`, `refundedAmount` and `refundPendingAmount` expose progress; 200 can still mean pending. Whole cancellation conflicts after any partial request. [State, retry and deployment semantics](PARTIAL_CANCELLATIONS.md).

## Whole-event cancellation

The API now documents 49 operations. `GET /event-cancellations` lists manageable events; `GET /event-cancellations/{eventId}?offset=0` previews/monitors all totals with 100 booking rows per page; `POST /event-cancellations/{eventId}` accepts a future published event cancellation with Idempotency-Key and reason, returns 202/Location. Current manager/organizer scope or administrator required; any admission or elapsed start blocks cancellation. Sales and admission close atomically and remaining simulated refunds recover in the worker. [Contract and operational details](EVENT_CANCELLATIONS.md).
