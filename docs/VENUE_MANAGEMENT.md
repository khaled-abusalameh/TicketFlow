# Theatres, halls and scoped permissions

Open `/management` from **Venues / المسارح**. The page supports English/Arabic, RTL, light/dark themes and mobile layouts. Public registration creates a customer account even if an old client sends `organizer: true`. Existing accounts and paid tickets are preserved by the additive migration.

## Responsibility matrix

| Permission | Account approval | Venues / halls | Event creation | Other boundaries |
| --- | --- | --- | --- | --- |
| Customer | None | No operational access | None | Own bookings and tickets |
| Ticket inspector | Administrator approves | Assigned active venues, published hall-backed events only | None | QR preview, one-time whole-group admission and recent history; no finance or management |
| Organizer | Administrator approves | Read layouts of explicitly assigned venues | Assigned active hall, current revision, free interval | Own event publication/reports/ticket validation |
| Venue manager | Administrator approves | Create venues; edit only venues assigned as Manager, their halls and organizer/inspector assignments | None as manager; an assigned organizer or administrator creates events | Cannot approve global roles, appoint another manager or view administrator audit/users |
| Administrator | Initial local operator bootstrap, then administrator approval | All venues, halls and assignments | Any active hall; owns events created personally | Account approval, scoped manager assignment and audit; existing event-owner checks still protect another organizer's reports/ticket views |

Global manager approval permits creating a new venue; it does **not** grant access to every existing venue. For an existing venue, the administrator must also assign the manager to it. A venue manager can assign an already-approved organizer to that venue, but cannot promote a customer into an organizer. Organizer permission is checked against SQL on every organizer request, so a stale access token cannot retain a revoked operational role.

## First administrator

The chosen person registers normally. An operator with local database access runs the command below **once**, after migration. There is no public bootstrap endpoint, built-in password or automatic elevation based on a claimed email.

```powershell
Set-Location E:\TicketFlow\repo
. ./scripts/local-env.ps1
dotnet src/TicketFlow.Api/bin/Release/net10.0/TicketFlow.Api.dll --migrate
dotnet src/TicketFlow.Api/bin/Release/net10.0/TicketFlow.Api.dll --bootstrap-admin registered-account@example.com
```

The command requires an existing registered account. It is idempotent for that existing administrator and refuses to bootstrap a different account once any administrator exists. An audit entry with an empty actor ID identifies the local operator bootstrap. Use the authenticated management screen for subsequent administrators. The nominated existing account on this workstation was promoted without changing its password.

For Compose, run the API executable inside the configured API container, where its SQL secret/configuration is already mounted. Never copy passwords/signing keys into commands or documentation.

## Normal workflow

1. People register their own customer accounts. Administrator opens **People & permissions**, enters their registered email and approves **Venue manager** or **Organizer**.
2. Administrator or approved manager creates a theatre/venue with a name and address. The creator receives a scoped Manager assignment. Administrator can assign another approved manager to that venue.
3. Its manager creates a hall: name, section name, 1–26 rows (A–Z), and 1–40 numbered seats per row. Capacity is calculated; the preview is a sample of up to four rows and eight columns. Each layout currently has one section and a rectangular arrangement.
4. Manager assigns the approved organizer by email under **Venue assignments**. The organizer sees only assigned venues and their hall layouts.
5. Organizer selects an active hall, event title, start/end date-time, currency and uniform seat price. Browser input uses the operator's local timezone and is converted to UTC. The server rejects past starts, invalid currency precision, stale layout revisions, inactive halls/venues, intervals over seven days and overlapping reservations.
6. The event is a draft. Open **Box office** to review and publish it. Venue name, hall name, seat labels, section and prices have been copied into independent event inventory.

The administrator can also create an event, but global administration does not override all pre-existing event-owner checks. A venue manager who also needs organizer duties should use an explicitly approved organizer account; the role-change form selects one operational permission at a time.

## Revisions, dates and archival

Updating a hall requires its current revision. Concurrent/stale edits return 409 instead of silently overwriting. Creating an event also supplies the layout revision, so an organizer cannot unknowingly buy a changed seating configuration. Each seat receives its own EF-owned Money value; sharing one owned instance across seats is invalid.

Hall intervals are half-open `[start, end)`: back-to-back events are allowed, overlapping events are not. Drafts reserve the interval as well as published events. Low-volume management mutations use a shared SQL application lock and a transaction, serializing permission changes, layout snapshots and interval checks. A successful event creation commits its seats, hall booking and audit entry together. This deliberately favors correctness and a simple administrative workload over maximum write throughput.

Editing a hall changes **future** event snapshots. Existing seat IDs, prices and sold/held seats are unchanged. Archiving a venue or hall prevents new event creation; it does not cancel existing drafts, paid orders or tickets. There is no destructive venue/hall delete operation. Existing events created before this milestone remain readable/bookable and retain their original free-form venue names.

## Changing access

Changing an account permission removes its previous venue assignments and revokes refresh families. The user signs in again for updated UI state. Repeating the same permission is a no-op. An administrator cannot demote their own account; serialized checks ensure another acting administrator remains when someone else is demoted.

Removing an organizer's venue assignment immediately prevents new event creation at that venue. Existing owned-event publication/reporting remains governed by current global Organizer permission and event ownership; removing a venue grant alone does not cancel existing work or tickets. Removing the global Organizer permission blocks those organizer endpoints too.

Audit history records actor ID, action, target ID and UTC time. The administrator page shows the latest 100 records; records are retained in SQL with no automatic cleanup. Account searches return at most 50 entries, venue lists at most 200, halls at most 100 and memberships at most 200. Search accounts by email when the initial list is full. No email invitation is sent automatically.

## API and client migration

Fourteen authenticated operations under `/api/v1/management` are documented in Scalar/OpenAPI and consumed by generated Angular functions. Responses are `no-store`; management requests share the existing per-account rate limiter. Typical failures are 400 validation, 403 permission, 404 missing resource, 409 conflict/stale revision and 429 rate limit.

This milestone intentionally changes **business authorization behavior**, even though the schema compatibility checker passes:

- The legacy registration flag no longer grants organizer privileges.
- Legacy `POST /api/v1/organizer/events` is deprecated and returns 409 `event.hall_required`. New clients must call `POST /api/v1/management/events`, supplying an assigned hall, current revision and end time. The older success schema is retained for generated-client transition, not a claim that free-form creation still succeeds.
- A valid JWT alone no longer proves organizer approval; current SQL permission is authoritative.

There are now 36 documented operations. The server-to-spec/client generation checks remain enabled; no compatibility check was suppressed to hide these policy changes.

## Verification and scope

Real SQL tests cover public role escalation, scoped access, manager escalation, competing bookings, stale revisions, immutable event seat snapshots, archival, role revocation with an existing token, audit attribution and invalid dimensions. Browser tests cover Arabic/English mobile/desktop accessibility and customer-only empty state. The opt-in real venue journey creates isolated test accounts, performs administrator approval through the UI, assigns a manager, creates a hall, assigns an organizer, creates/publishes an event and verifies denied access/revocation and preserved event seats.

```powershell
. E:\TicketFlow\work\env.ps1
$env:PLAYWRIGHT_BROWSERS_PATH='E:\TicketFlow\tooling\playwright'
Set-Location E:\TicketFlow\repo\web
npx playwright test e2e/management.spec.ts
$env:TICKETFLOW_FULL_STACK='1'
npx playwright test e2e/venues-live.spec.ts --reporter=list
Remove-Item Env:TICKETFLOW_FULL_STACK
```

The live harness needs a running native stack or the complete Compose environment. Its fixture provisioning script requires local SQL/container operator privileges and only elevates generated `@example.test` accounts. This is test setup outside HTTP, not a public role-grant mechanism. Respect the authentication rate-limit window between real journeys. Test output stays on E: locally; no fixture tokens or passwords belong in committed evidence.

Group booking, paid cancellation/refunds, dedicated gate staff and one-time admission/check-in remain subsequent milestones. Flexible aisle/section drawing, automatic draft interval expiry, recurrence and an invitation/email service are not implemented here. Existing container vulnerability findings remain documented in [SECURITY_INVENTORY.md](SECURITY_INVENTORY.md).

## Gate staff

Administrators can approve **Ticket inspector**; administrators and scoped managers can assign an already-approved inspector to a venue. Staff sign in again and open `/gate`. Removing the assignment or global Inspector role blocks subsequent gate operations even with an old JWT. [Arabic setup, gate workflow and duplicate-use rules](TICKET_ADMISSION.md).
