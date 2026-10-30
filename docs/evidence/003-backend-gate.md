# Backend milestone verification

Source: [GitHub Actions run 41130205076](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41130205076), commit `798ee0c82112c11f55f37b70ac32c7c1d82a812b`, executed 2026-10-30 UTC / 2026-10-31 Amman. Both jobs completed successfully. Exact counts below were read from the completed job logs.

## Backend

```text
dotnet restore --locked-mode
dotnet build --no-restore -c Release
dotnet test --no-build -c Release --filter 'Category!=Benchmark&Category!=Load' --logger trx
dotnet format --verify-no-changes --no-restore

ArchitectureTests: Passed 2, Failed 0, Skipped 0.
UnitTests: Passed 39, Failed 0, Skipped 0.
IntegrationTests: Passed 48, Failed 0, Skipped 0.
```

Total: **89 backend tests**. Unit tests comprise 31 domain specifications, 4 booking/application cases and 4 identity-validation cases. The integration project includes 7 non-container API/resilience checks and 41 container cases. Container fixtures use real SQL Server, Redis and RabbitMQ where required. Architecture checks are reported separately. The opt-in SQL/cache benchmarks and larger HTTP load experiment are excluded from this normal suite.

Coverage includes authenticated booking contention, refresh reuse and ownership attacks, three inventory strategies, actual Redis outage, broker retry/dead-lettering, actual worker-process interruption/redelivery, cross-host SignalR, trace propagation, readiness, stale-hold cleanup and weekly revenue exports. A passing test count is not a coverage percentage or proof of every failure mode.

## Frontend skeleton

```text
npm ci
npm run lint                 All files pass linting.
npm test -- --watch=false    2 test files, 4 tests passed.
npm run build               229.45 kB initial raw / 64.01 kB estimated transfer.
```

These are bootstrap/clock checks and an SSR-capable skeleton build. There are no product screens, browser E2E, accessibility screenshots or Lighthouse results yet. Transfer size is the CLI estimate, not a measured network result.

## Local checks

The E: toolchain also built with zero warnings/errors and passed 48 local backend checks: 39 unit, 2 architecture and 7 non-container integration/API/resilience cases. This Windows host has no Docker daemon; the other 41 cases ran in CI, not locally.
