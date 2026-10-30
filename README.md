# TicketFlow

Event ticketing built around one hard constraint: competing customers must never buy the same seat.

**Work in progress.** The domain, EF mappings/migrations, transactional booking store and simulated payment service are implemented. Container-backed validation is pending on GitHub Actions; booking HTTP endpoints and product screens are pending. No performance or scalability claims are made at this stage.

## Stack

.NET 10 LTS, Angular 22 standalone/zoneless with SSR and Vitest. Planned infrastructure: SQL Server, Redis, RabbitMQ and SignalR. See [dependency decisions](docs/DEPENDENCIES.md).

## Run the walking skeleton

Prerequisites: .NET SDK from global.json and Node 24.22.2.

```sh
dotnet run --project src/TicketFlow.Api
cd web && npm ci
npm start
```

The frontend is intentionally a route outlet only until the design brief is approved. The API exposes `/api/v1/system/time`, `/health/live`, and development-only `/openapi/v1.json`. The server time contract supports the upcoming hold countdown.

## Architecture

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

## Evidence

| Measure | Result |
| --- | --- |
| Local backend tests | 40 passed: 31 domain, 4 application, 2 architecture, 3 API contracts; container tests excluded |
| Frontend tests | 4 passed across 2 files |
| Skeleton browser bundle | 229.45 kB raw; CLI estimated transfer 64.01 kB |
| Booking latency / throughput | Not measured; store implemented, HTTP flow pending |
| SQL logical reads | Not measured |
| Lighthouse / seat-map frame rate | Not measured; design approval pending |

[Milestones](docs/PROGRESS.md) distinguish delivered work from planned work. Measurements will link to raw output and document the hardware, workload and commit used.

## Engineering judgment

Start with a modular monolith. Add abstractions only where they protect a real boundary. Do not add MediatR, a generic repository over EF Core, or a distributed service split by habit. Never replace SQL Server concurrency tests with an in-memory database and call them equivalent.
