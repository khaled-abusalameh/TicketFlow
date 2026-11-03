# Container development stack

The Compose stack builds the non-root API, worker and Angular SSR images, then runs two APIs behind Nginx, SQL Server Developer, Redis 8.10.3, RabbitMQ 4.4.0 and an OpenTelemetry collector. All upstream images are pinned by digest in the Dockerfiles and Compose file. This is a loopback development deployment with simulated successful payments, not an Internet production configuration.

## Local prerequisite currently blocked

On 2026-11-01 this workstation reported `HypervisorPresent=false` and `VirtualizationFirmwareEnabled=false`; Docker is not installed. Linux containers cannot start until virtualization is enabled in BIOS/UEFI and a supported Linux container engine is installed. No firmware settings were changed and no reboot was initiated. The existing native application remains available on port 4207.

Keep Docker's installation and Linux VM disk on E: **before its first startup**. Docker Desktop documents the installer switches `--installation-dir=E:\TicketFlow\tooling\Docker` and `--wsl-default-data-root=E:\TicketFlow\docker-data`. Confirm that the installed version supports those switches and that its disk-image location is E:. Image layers, build cache and container writable layers live in that engine disk; moving only repository files is insufficient. Windows/WSL OS components are managed by Windows and are distinct from project assets. Review Docker Desktop's license eligibility if choosing that engine.

References: [Windows requirements and installer options](https://docs.docker.com/desktop/setup/install/windows-install/), [WSL disk location](https://docs.docker.com/desktop/features/wsl/), [WSL virtualization prerequisites](https://learn.microsoft.com/en-us/windows/wsl/install-manual).

## Initialize and run

Prerequisites: an x64 Linux Docker engine with Compose, its storage configured on E:, and a checkout at `E:\TicketFlow\repo`. SQL Server Developer is for development/testing; review its license before passing the explicit acceptance switch.

```powershell
Set-Location E:\TicketFlow\repo
./scripts/initialize-compose.ps1 -AcceptSqlDeveloperEula
docker compose --env-file E:\TicketFlow\work\compose.env up -d --build --wait --wait-timeout 240
```

Open <http://127.0.0.1:8087>. SQL and RabbitMQ durable data are bind-mounted from `E:\TicketFlow\data\compose`; they are separate from the existing native database and broker. SQL directory initialization runs once per startup before SQL, followed by a one-shot migration/seed service. API and worker wait for migration completion and healthy Redis/RabbitMQ. The frontend waits for both APIs; Nginx waits for the frontend and worker. One explicit demo event is seeded idempotently. This is database seed data, not a frontend fallback.

Credentials are random and preserved across initialization. Host files are in `E:\TicketFlow\work\compose-secrets`, outside Git, with a restricted parent directory. Read-only secret mounts feed the processes without embedding credentials in images or Compose environment interpolation. Redis requires authentication and is an expendable nonpersistent cache. SQL uses its development administrator account in this local stack; a restricted application database account is a production hardening requirement.

Only the proxy (8087), collector health (13133) and Prometheus metrics (18889) bind to host loopback. Database, Redis, AMQP and broker management ports are not published. The network uses `172.30.87.0/24`; choose a non-overlapping subnet if necessary and update both the proxy address and trusted-proxy setting together. API forwarding trusts only that proxy address. Logs rotate at three 10 MB files per long-lived service.

## Realtime and verification

Nginx hashes an HttpOnly affinity cookie across the two APIs. Negotiation and the subsequent WebSocket connection reach the same API, including fallback/reconnect requests. Redis broadcasts seat changes across API instances. Nginx forwards WebSocket Upgrade/Connection headers, disables hub buffering and allows a 120-second read timeout. Its access log omits query strings so hub bearer tokens are not logged. The local-only upstream response header lets tests prove that the two users actually reached different API containers.

API readiness checks SQL. Worker health requires a recent successful SQL report-queue scan plus an open broker connection and connected Redis client; it is not proof that every consumer is making progress. The real workflow test provides the delivery check. The collector exports traces to its container log and metrics at <http://127.0.0.1:18889/metrics>; these are development diagnostics, not a persistent telemetry backend.

```powershell
. E:\TicketFlow\work\env.ps1
$env:PLAYWRIGHT_BROWSERS_PATH='E:\TicketFlow\tooling\playwright'
$env:TICKETFLOW_BASE_URL='http://127.0.0.1:8087'
$env:TICKETFLOW_FULL_STACK='1'
$env:TICKETFLOW_COMPOSE='1'
Set-Location E:\TicketFlow\repo\web
npx playwright test e2e/race.spec.ts --output=test-results/race --reporter=list
# Respect the 10/minute authentication limit shared by this client's IP.
Start-Sleep -Seconds 60
npx playwright test e2e/worker.spec.ts --output=test-results/worker --reporter=list
Remove-Item Env:TICKETFLOW_BASE_URL,Env:TICKETFLOW_FULL_STACK,Env:TICKETFLOW_COMPOSE
```

The Compose GitHub workflow builds images, starts the actual stack, reruns migrations/seed, checks distinct API routing, live seat delivery, Ready QR, notification, receipt and revenue export, then checks telemetry and non-root application users. No HTTP fixtures are used. CI runs on an isolated Linux runner; that does not imply local Windows containers ran.

The second journey races two buyers for A01 across different APIs, requires HTTP 201/409 and one SQL-paid winner, checks cross-owner denial, and waits for the actual worker ticket. Both PDFs are verified and the race checkpoints are rendered into a masked GIF. See [race evidence and reproduction](evidence/009-live-race.md).

## Stop and preserve data

```powershell
Set-Location E:\TicketFlow\repo
docker compose --env-file E:\TicketFlow\work\compose.env down
```

This preserves bind-mounted SQL/RabbitMQ data and credentials. Do not delete secrets independently of retained database/broker data, or those credentials will no longer match. The native Windows services and database are untouched. Destructive reset and production rollout are not part of this milestone.
