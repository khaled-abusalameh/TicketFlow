# TicketFlow

Event ticketing built around one hard constraint: competing customers must never buy the same seat.

**Work in progress — product screens implemented.** The owner approved [The Box Office](docs/design/BRIEF.md) on 2026-11-01. Discover, the 500-seat map, checkout, tickets, organizer dashboard and authentication now share bilingual light/dark design tokens. Authenticated booking, rotating sessions, cache-aside, durable projections, cross-host SignalR and reporting have separate real-infrastructure checks. See [screen evidence and limitations](docs/evidence/004-product-screens.md).

## Stack

.NET 10 LTS, Angular 22 standalone/zoneless with SSR and Vitest. SQL Server, Redis, RabbitMQ and SignalR are exercised in integration tests and the full Compose stack. See [dependency decisions](docs/DEPENDENCIES.md).

## Run locally

Prerequisites: .NET SDK from global.json and Node 24.22.2.

Each ready seat downloads as an Arabic/English admission PDF with embedded fonts and its own signed QR. The booking download combines one page per seat. See [PDF setup and verification](docs/TICKET_PDF.md) and the [synthetic preview](output/pdf/ticketflow-bilingual-demo.pdf).

```sh
dotnet run --project src/TicketFlow.Api
cd web && npm ci
npm start
```

The frontend development proxy forwards `/api` and `/hubs` to `http://127.0.0.1:5057`. The native Windows API/worker/SQL/RabbitMQ/Redis workflow runs locally: [start, verify and stop](docs/LOCAL_WINDOWS.md), [real booking-to-QR/report evidence](docs/evidence/005-local-worker.md). The complete Compose stack separately passed [Linux CI verification](docs/evidence/006-compose.md); Windows container startup still requires virtualization and Docker. `/styleguide` works independently of those services. For SSR against another API origin, set `TICKETFLOW_API_ORIGIN`. Production has no sample-data fallback.

Browser UI checks use explicit test-only fixtures: `cd web && npx playwright install chromium && npx playwright test`. They cover seven screens at two widths, two languages and two themes, plus booking/error/keyboard and print flows. A separate Docker-backed check runs real Kestrel, SQL Server and Redis: after building and installing the browser, run `dotnet test tests/TicketFlow.IntegrationTests -c Release --no-build --filter 'Category=Browser'`. It starts its own frontend on port 4207 and API on 5057; keep those ports free. It verifies the SQL winner after two real browser accounts compete.

## Venues and permissions

Open `/management` after signing in. Administrators approve accounts; venue managers maintain their assigned theatres, halls and seat counts; organizers create events only in assigned halls. Existing event seats remain unchanged when a hall layout changes. Public registration creates customer accounts only. [Setup, responsibility matrix and migration notes](docs/VENUE_MANAGEMENT.md) · [Verified screenshots and test evidence](docs/evidence/012-venue-management.md).

## Group bookings

Choose up to ten seats in one event for one atomic reservation and payment, with a separate ticket/QR per seat. Members can arrive independently; download individual bilingual PDFs or all pages together. [Behavior, compatibility and deployment](docs/GROUP_BOOKINGS.md) · [Native and Compose verification](docs/evidence/013-group-bookings.md).

## Ticket gate

Approve a Ticket inspector account, assign its venue, then open `/gate` to scan, inspect and confirm one-time seat entry. Duplicate scans show the original operator/time and cannot create another admission. [Account setup and operating guide](docs/TICKET_ADMISSION.md).

## API reference

Development-only [Scalar with JWT authorization](http://127.0.0.1:5057/scalar/v1) documents all 41 HTTP operations. See the [integration/versioning guide](docs/API.md) and [committed OpenAPI contract](docs/api/openapi.v1.json). Angular uses generated request functions and models; CI rejects server/spec/client drift and breaking changes against the PR/push baseline.

## Booking management

[My bookings](http://127.0.0.1:4207/bookings) supports whole-group cancellation, mandatory reasons, scoped operator permissions and durable **simulated** full refunds. Admitted tickets cannot be cancelled, including by an administrator. Paid seats release only after refund confirmation; old QR/PDF admission is rejected. See [policy, permissions and recovery](docs/CANCELLATIONS.md) and [verification evidence](docs/evidence/015-cancellations.md).

## Architecture

The container stack is now defined in [compose.yaml](compose.yaml), with [setup and storage instructions](docs/COMPOSE.md). It includes Redis 8, two APIs, the worker, SQL, RabbitMQ, SSR frontend, Nginx and telemetry. Local Windows execution requires enabling firmware virtualization first; see the runbook for the observed blocker and E: disk requirements.

```mermaid
flowchart LR
    Web[Angular + SSR] --> Api[ASP.NET Core API]
    Api --> Application
    Application --> Domain
    Api --> Infrastructure
    Infrastructure --> Application
    Infrastructure --> Domain
```

Architecture tests enforce inward dependencies. API contract tests use WebApplicationFactory. Angular tests cover bootstrapping and server-clock skew. Run `pwsh scripts/verify.ps1` to verify both stacks.

The full verification script requires Docker for integration tests. On a machine without Docker, `pwsh scripts/verify.ps1 -SkipContainers` explicitly runs the smaller local subset. Both modes exclude the opt-in benchmark/load experiments, which have separate GitHub workflows. A subset pass does not imply that container tests ran locally.

## Approved design

A neighbourhood box office: bold concert posters, warm paper and numbered ticket stubs.
English display typography and considered Arabic RTL share one coherent identity, with separately designed light/dark palettes.
A ticket tear marks confirmed payment; precise seating and useful organizer data remain the focus. [Approval brief](docs/design/BRIEF.md).

## Evidence

| Measure | Result |
| --- | --- |
| Backend tests on commit 798ee0c | 89 passed: 39 unit/application, 2 architecture, 48 integration/API/resilience; [test breakdown and CI](docs/evidence/003-backend-gate.md) |
| Frontend tests on the same commit | 4 passed across 2 files; lint and production build passed |
| Skeleton browser bundle | 229.45 kB raw; CLI estimated transfer 64.01 kB |
| 5,000 customers / 500 seats | 500 paid winners, zero duplicates; 256 max in-flight; [exact workload](docs/evidence/contention-cb24a2f/README.md) |
| Contended hold attempts (TestServer, 2 CPUs) | 162.93/s; median 1,470.69 ms; p95 2,380.80 ms; includes rejected contenders, excludes network/proxy |
| SQL logical reads, 1M seats | SARGability 19,562 → 5; covering 1,106 → 16; keyset 95 → 3; [plans and methodology](docs/sql/README.md) |
| 500-seat read model, SQL → cache | Median 3.0321 → 1.0260 ms; p95 5.3988 → 2.0646 ms; [workload and limitations](docs/evidence/cache-b8ccd90/README.md) |
| Lighthouse / seat-map frame rate | Not measured; dedicated performance pass pending |
| Bilingual ticket PDF | Native and non-root Compose downloads verified; embedded fonts, one page and QR decoded from the rendered file; [evidence](docs/evidence/007-ticket-pdf.md) |
| API contract and generated client | 22 documented operations; real Scalar JWT request, generation drift and semantic breaking-change checks passed; [evidence](docs/evidence/008-api-contract.md) |

[Milestones](docs/PROGRESS.md) distinguish delivered work from planned work. Measurements will link to raw output and document the hardware, workload and commit used.

## Measured changes

| Measure | Before | After |
| --- | ---: | ---: |
| Domain mutation score | 65.04% | 79.65% |
| 500-seat cache decode allocation | 404.69 KiB | 223.77 KiB |
| 5,000-seat cache decode allocation | 4,084.47 KiB | 2,277.46 KiB |
| Native k6 hold p95 | 261.39 ms | 689.31 ms (worse) |

Both native k6 runs and the separate two-API Compose run produced 100 paid winners and 400 expected conflicts from 500 attempts, with zero duplicate sales. The supported optimization is roughly 45% less cache decode allocation; these single load runs do not establish an overall latency or capacity improvement. [Exact workload, raw evidence and limits](docs/evidence/010-measurements.md) · [Reproduction](docs/PERFORMANCE.md).
## Live race

![Two buyers race for one seat; only the winner receives a ticket](docs/evidence/seat-race.gif)

Four actual browser checkpoints, with the admission QR masked. The live race checks HTTP 201/409, SQL ownership, SignalR delivery and the worker-ready ticket; the Compose job additionally requires distinct API backends behind Nginx. [Method, reproduction and limitations](docs/evidence/009-live-race.md).

## Engineering judgment

[System diagrams and pattern trade-offs](docs/ARCHITECTURE.md) · [Operations guide](docs/OPERATIONS.md) · [Retention and replay](docs/RETENTION.md) · [Dependency/license inventory](docs/DEPENDENCIES.md) · [Current vulnerability findings](docs/SECURITY_INVENTORY.md). The image audit found open Critical/High occurrences; this development stack is not approved for production. [Milestone 7 evidence](docs/evidence/011-operational-inventory.md).

Start with a modular monolith. Add abstractions only where they protect a real boundary. Do not add MediatR, a generic repository over EF Core, or a distributed service split by habit. Never replace SQL Server concurrency tests with an in-memory database and call them equivalent.

Independent seat tickets and separate arrivals: [operating guide](docs/INDEPENDENT_TICKETS.md) · [current verification](docs/evidence/016-independent-seat-tickets.md).

Cancel one unused paid seat without affecting its group: [partial cancellation and simulated refund guide](docs/PARTIAL_CANCELLATIONS.md). Choose the seat in My bookings, review its price and confirm; entry permanently prevents cancellation of that seat.

Cancel a whole future event, stop sales/admission and track remaining simulated refunds: [event cancellation guide](docs/EVENT_CANCELLATIONS.md). Open Event cancellation from Venues or Box office.
