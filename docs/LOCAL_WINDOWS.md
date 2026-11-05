# Local Windows workflow

This machine's development setup lives under `E:\TicketFlow`. It uses the existing SQL Server `SQL2022` instance and a dedicated `TicketFlow_Local` database whose MDF/LDF files are in `E:\TicketFlow\data`. It does not install Windows services or change the existing Redis service on port 6379. This is a native development setup, separate from the verified Linux Compose deployment.

## Prerequisites already prepared on this workstation

- Repository: `E:\TicketFlow\repo`; release-built API and worker.
- .NET 10 and Node 24 under `E:\TicketFlow\tooling`; `E:\TicketFlow\work\env.ps1` sets PATH, package caches, CLI home and temporary directories to E:.
- Migrated local SQL database, with integrated access for the current Windows user. Run these commands as that user, not a different sandbox identity. SQL service data permissions are scoped to the project data folder.
- Official portable OTP 29.1.2 extracted to `tooling\erlang-29.1.2`, RabbitMQ 4.4.0 to `tooling\rabbitmq\rabbitmq_server-4.4.0`. See [download hashes and licenses](DEPENDENCIES.md#local-native-runtime-2026-11-01).
- Existing Windows Redis 3.0.504 executable, CLI and EventLog DLL copied into `tooling\redis-local`. This archived runtime is only a loopback development compatibility check. Modern Redis 8 has passed in Linux Compose; native Windows containers remain blocked; do not use this setup for production.
- Playwright Chromium installed with `PLAYWRIGHT_BROWSERS_PATH=E:\TicketFlow\tooling\playwright`; the API's matching browser powers [bilingual ticket PDFs](TICKET_PDF.md). Follow that guide after package upgrades.

The scripts below configure and run these prerequisites; they are not an installer or database migration tool.

## Start and verify

```powershell
Set-Location E:\TicketFlow\repo
./scripts/initialize-local-services.ps1
./scripts/start-local-service.ps1 -Service Redis
./scripts/start-local-service.ps1 -Service Rabbit
. ./scripts/local-env.ps1
& E:\TicketFlow\tooling\redis-local\redis-cli.exe -p 6387 ping
& E:\TicketFlow\tooling\rabbitmq\rabbitmq_server-4.4.0\sbin\rabbitmq-diagnostics.bat -q check_running
# Wait for PONG and a running broker before starting the applications.
./scripts/start-local-service.ps1 -Service Api
./scripts/start-local-service.ps1 -Service Worker
Invoke-RestMethod http://127.0.0.1:5057/health/ready
```

Start Angular separately if it is not already running:

```powershell
. E:\TicketFlow\work\env.ps1
Set-Location E:\TicketFlow\repo\web
npm start -- --host 127.0.0.1 --port 4207
```

Open <http://127.0.0.1:4207>. API readiness checks SQL; it does not prove delivery by the worker. Check the worker logs and run the full workflow below for that proof. The start command launches a hidden process and records its PID; a successful launch is not a readiness assertion. Repeated starts of a recorded live process are ignored.

All application listeners are loopback-only: API 5057, Redis 6387, RabbitMQ AMQP 5677, Erlang distribution 25677 and EPMD 43699. RabbitMQ uses a dedicated `ticketflow-local` vhost and its loopback-restricted development guest account. Management HTTP is not enabled. The Erlang cookie is generated in `data\rabbitmq\erlang.args` with access restricted to the current Windows user. The API signing key is encrypted with Windows CurrentUser DPAPI in `work\local-api-key.dpapi`; initialization preserves existing keys. Never commit either file. API and worker share Redis for cache invalidation and SignalR broadcasts. Demo payments are forced to succeed locally; no real provider is called.

Logs and PID files: `E:\TicketFlow\work\local-services`. Broker durable data/logs: `E:\TicketFlow\data\rabbitmq`. Redis is an expendable cache with persistence disabled; SQL and the broker retain the durable workflow state.

## Real workflow check

```powershell
. E:\TicketFlow\work\env.ps1
$env:PLAYWRIGHT_BROWSERS_PATH='E:\TicketFlow\tooling\playwright'
$env:TICKETFLOW_FULL_STACK='1'
Set-Location E:\TicketFlow\repo\web
npx playwright test e2e/worker.spec.ts --reporter=list
Remove-Item Env:TICKETFLOW_FULL_STACK
```

The opt-in test creates two fresh `example.test` demo accounts and one two-seat demo event. It checks browser hold/payment, an actual Sold SignalR frame in another browser, worker-ready ticket/QR, internal notification, bilingual admission PDF download, organizer QR verification and an asynchronous CSV containing exactly 35 JOD. It does not mock API responses. The PDF and expected QR are saved under `web\test-results`; run the [PDF checker](TICKET_PDF.md#verification) to decode the rendered download. Fixtures are retained in this local demo database for inspection; repeated runs add independent fixtures. Screenshots/traces under `web\test-results` are local and Git-ignored. Treat traces and QR screenshots as private test artifacts. This test is excluded from normal fixture-only CI and the separate SQL race harness.

## Stop / restart

```powershell
Set-Location E:\TicketFlow\repo
./scripts/stop-local-service.ps1 -Service Worker
./scripts/stop-local-service.ps1 -Service Api
./scripts/stop-local-service.ps1 -Service Rabbit
./scripts/stop-local-service.ps1 -Service Redis
```

Stops validate that the recorded process belongs to this repository's service wrapper. RabbitMQ is stopped through its authenticated CLI; other project process trees are terminated. Interrupted SQL transactions roll back and durable worker jobs resume after restart. The shared SQL Server and existing Redis Windows services are untouched. The broker's loopback EPMD helper can remain available for a subsequent restart. Angular is stopped in its own terminal.

## Booking cancellation and refunds

Open <http://127.0.0.1:4207/bookings> after signing in. [Cancellation operations](CANCELLATIONS.md) explains current owner/operator permissions, the event-start cutoff, the strict admission exclusion and simulated refunds. Keep both API and worker running so pending refunds and owned Redis-token cleanup recover after interruption. The native migration was backed up and verified as recorded in [cancellation evidence](evidence/015-cancellations.md).
