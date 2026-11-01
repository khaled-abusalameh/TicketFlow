# Two-API Compose verification — 2026-11-01

Verified code: `4c36fe2`. The actual container deployment passed in [Compose run 41285365789](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41285365789). The standard backend, frontend and real-SQL browser jobs also passed in [Verify run 41285365869](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41285365869). [Configuration and local storage instructions](../COMPOSE.md).

The Linux x64 GitHub runner built the multi-stage API, worker and SSR frontend images and started SQL Server, Redis, RabbitMQ, a migrator, two API instances, the worker, frontend, Nginx and the telemetry collector. SQL data-directory initialization completed, and all configured health checks passed. Re-running the migrator succeeded and a SQL assertion confirmed exactly one seeded demo event.

The unmocked browser scenario passed in **15.8 seconds total**. Affinity cookies routed the organizer to `172.30.87.7:8080` and the buyer to `172.30.87.8:8080`, proven by proxy response headers. The organizer received an actual `SeatChanged` Sold WebSocket frame while the buyer booked and paid through the other API. The test then checked a Ready ticket, rendered signed QR, one matching notification, a downloaded PDF receipt, organizer QR validation, and a completed CSV containing exactly 35 JOD.

Demo fixture IDs: event `afed5589-2906-4f88-997d-557debb3c21c`; order `e135413d-b030-4799-b2af-10083cf5f049`. These are ephemeral CI fixtures. No credentials or QR payloads are included here.

The same job confirmed:

- Redis reported **8.10.3**.
- The collector health endpoint reported available; exported HTTP duration metrics were present, and trace batches reached the collector's debug exporter.
- API 1, API 2, worker, frontend and proxy ran with nonzero UIDs.
- The full stack was stopped successfully after verification. No external deployment was published.

Local checks: Compose 5.6.1 `config --quiet`, .NET Debug build with zero warnings/errors, formatting, 48 non-container backend checks, Angular lint, and production SSR host filtering (loopback 200, an untrusted hostname 400). Registry pinning initially encountered a legacy SQL manifest representation; the corrected schema-v2 digest was retrieved and verified by digest before the successful pull. SSR initially rejected loopback hosts; the final allowlist names only `127.0.0.1` and `localhost`.

**Local Windows execution remains blocked.** The workstation reports firmware virtualization disabled and has no Docker daemon. Only the standalone Compose CLI was installed on E:. Local project source, configuration and secrets are on E:, with durable container data paths configured under `E:\TicketFlow\data\compose`; a future Linux engine's image/cache/VM storage must also be configured on E: before first use. No BIOS settings, OS features or reboot were changed. This evidence demonstrates actual Linux CI execution, not Windows container execution.

Limits: a single development host, simulated payments, one complete browser scenario, no load/failover capacity claim, and no production TLS/secret-manager rollout. The worker heartbeat is a dependency/SQL-loop check, not a guarantee of consumer throughput. The telemetry check proves ingestion and metrics exposure; the earlier messaging tests remain the separate trace-propagation evidence. Full image-layer vulnerability auditing and production hardening are not claimed by the digest pins.
