# Operations guide

This is a development deployment with simulated payments. [Architecture](ARCHITECTURE.md), [security inventory](SECURITY_INVENTORY.md), [retention](RETENTION.md), [native Windows setup](LOCAL_WINDOWS.md) and [Compose setup](COMPOSE.md) are complementary. All workstation project files, caches, logs, backups and tools belong under `E:\TicketFlow`; CI uses isolated Linux runner storage.

## Start, stop and verify

Use the exact initialization/start commands in the native or Compose guide; do not mix their SQL databases, ports, brokers or secrets. Native order is SQL availability, Redis, RabbitMQ, API, worker, then Angular. Native UI is `http://127.0.0.1:4207`, API `http://127.0.0.1:5057`; Compose UI is `http://127.0.0.1:8087`. Local containers remain unavailable until firmware virtualization and an E:-backed engine are configured.

```powershell
Set-Location E:\TicketFlow\repo
. E:\TicketFlow\work\env.ps1
Invoke-RestMethod http://127.0.0.1:5057/health/ready
sqlcmd -S '.\SQL2022' -E -C -d TicketFlow_Local -b -i scripts/audit/retention-status.sql
```

The SQL script is read-only, reports aggregate counts/ages/storage, never selects credentials or payloads, and times out on locks after two seconds. Its expired-session count is a review candidate, not deletion authorization. Full scans can add load on a large production database; use a maintenance window and appropriate monitoring permissions.

API readiness covers SQL. Worker health covers recent report-queue scanning plus broker/Redis connectivity; it does not certify every consumer. Acceptance after a restart/upgrade must include a new simulated booking, Ready ticket/PDF, notification, cross-browser Sold update and organizer CSV. Follow the real Playwright workflow commands in the setup guides; tests create data and require the authentication rate-limit interval.

Stop native API/worker with `scripts/stop-local-service.ps1 -Service Api` and `-Service Worker` before rebuilding their Release binaries. Stop Rabbit/Redis only after applications, using the same script. Stop Angular in its terminal. Compose `down` preserves bind-mounted data; never delete `data/compose` as a restart technique. Pending SQL transactions roll back and durable messaging resumes after restart; inspect lag to establish recovery.

## Upgrade and rollback

1. Record the current commit, image digests, schema migration and configuration version. Read new advisories and [license exceptions](DEPENDENCIES.md); refresh package and full-image evidence.
2. Back up SQL and retain the matching restricted secret files. Rehearse migration and restoration against an isolated copy before changing the active database.
3. Restore locked packages, build, run the required Verify/API-contract/Compose checks and the relevant feature tests. Regenerate OpenAPI/client for contract changes. Install the matching Playwright browser after Playwright upgrades.
4. Deploy during a maintenance window. Compose's migration/seed service runs before API/worker. Validate health and the complete delivery workflow, then monitor errors, queue ages, dead letters and database waits.
5. Roll back binaries/images only when the old code supports the migrated schema. Otherwise restore the rehearsed backup into an isolated replacement and coordinate the data-loss/replay boundary. There is no general automatic down-migration or zero-downtime guarantee.

Do not downgrade a schema or purge queues just to obtain a green readiness response. User traffic and worker processing must be quiesced for a coordinated database/broker recovery; events already emitted after a SQL backup can otherwise refer to absent state.

## Venue administration

Apply the additive `VenueManagement` migration before running the new app. Establish the first administrator using the operator-only CLI in [venue management](VENUE_MANAGEMENT.md#first-administrator); it promotes an existing account and never creates or changes its password. Public registration no longer grants organizer rights. Administrators approve account roles, then assign venue managers; managers assign approved organizers to individual venues. Recheck old event-creation clients: the legacy free-form route now returns 409.

Global role changes remove venue assignments and revoke refresh sessions; existing access tokens cannot bypass the current database policy. Scoped removal immediately prevents new allocations for that venue, while existing event ownership remains. Audit records are retained without automatic cleanup. [Architecture decision](adr/013-venues-and-scoped-permissions.md).

## Backups and restore drills

SQL contains authoritative orders, inventory, identities, outbox/inbox and projections. Back up SQL with a supported SQL Server backup command, `COPY_ONLY` for an ad hoc full backup and `CHECKSUM`; use a unique file under `E:\TicketFlow\backups`. Grant the SQL service identity only the required directory access. Back up with the database's chosen recovery model/log policy; no point-in-time recovery or RPO/RTO is promised by this repository.

Example for the native database, after creating the restricted backup directory and replacing the timestamp with a unique run identifier (documented only; not executed by this milestone):

```sql
BACKUP DATABASE [TicketFlow_Local]
TO DISK = N'E:\TicketFlow\backups\TicketFlow_Local_YYYYMMDD_HHMMSS.bak'
WITH COPY_ONLY, CHECKSUM, COMPRESSION, STATS = 10;
RESTORE VERIFYONLY
FROM DISK = N'E:\TicketFlow\backups\TicketFlow_Local_YYYYMMDD_HHMMSS.bak'
WITH CHECKSUM;
RESTORE FILELISTONLY
FROM DISK = N'E:\TicketFlow\backups\TicketFlow_Local_YYYYMMDD_HHMMSS.bak';
```

For Compose, host paths must map to a path visible to the SQL container; the native E: path is not directly usable inside Linux. Add a dedicated restricted backup mount before using the equivalent SQL command. Do not place backup files in a public web directory.

`RESTORE VERIFYONLY ... WITH CHECKSUM` checks the backup, but is not a restore drill. Restore to a **new database and new MDF/LDF paths**, run integrity checks, migration compatibility and an isolated end-to-end booking, then record recovery time and data boundary. Never test restoration over `TicketFlow_Local`. A backup/restore drill was documented, not executed in this milestone.

Preserve RabbitMQ definitions, permissions and durable data with a broker-supported consistent backup/restore procedure; raw copies of a live data directory are not a recovery plan. Reconcile queue state with SQL outbox/inbox before resuming. Redis is expendable cache/backplane state and must not restore stale reservation ownership over SQL. Secure backups contain personal information and need access controls and an explicitly selected retention policy.

## Secrets, logs and monitoring

- Native JWT material is CurrentUser-DPAPI protected in `work/local-api-key.dpapi`; the Erlang cookie and Compose secret files are outside Git. Restore with the matching identity/configuration; do not print resolved Compose secrets or connection strings into evidence.
- Coordinate signing-key changes across API/worker and plan session/token invalidation. The current configuration is not a managed key-ring service. Do not rotate credentials without coordinating existing SQL/broker persistent data.
- Compose long-lived services rotate three 10 MB log files. Native stdout/stderr files in `work/local-services` have no automatic retention policy: stop the owning process, archive to a restricted E: directory, and restart. Never truncate files used as incident evidence before securing a copy.
- Preserve trace IDs, UTC times, image/commit identities and aggregate state for incidents. Redact Authorization/Cookie headers, refresh credentials, passwords, ticket QR/signatures, customer details and CSV/PDF contents.
- Monitor outbox oldest pending age/attempts, queue ready/unacknowledged counts and consumer activity, dead letters, report queue age, SQL deadlocks/lock waits, API error/latency rates and memory. Baseline measurements are in [PERFORMANCE.md](PERFORMANCE.md); they do not establish sustained capacity or an SLO.
- Authentication throttling is per IP and API process, not a cluster-wide quota. Loopback binding, trusted proxy forwarding and development-only Scalar are intentional. Production needs TLS, least-privilege SQL credentials, licensed SQL deployment, durable telemetry and the release blockers in the security inventory resolved.

## Incident routing

| Symptom | First checks | Recovery boundary |
| --- | --- | --- |
| SQL failures/deadlocks | SQL readiness, waits, structured trace and [deadlock guide](runbook/deadlock.md) | Retry only appropriate idempotent operations; preserve transaction/fence semantics |
| Redis down or cache stampede | Redis connectivity, SQL capacity, [Redis guide](runbook/redis-outage.md) | Reads fall back to SQL; live updates may lag. Restore Redis and refresh client snapshots; never clear SQL sold state |
| Paid but no Ready ticket | Published/pending outbox, queue consumers, inbox/projection rows, [queue guide](runbook/stuck-queue.md) | Preserve original message ID when replaying; no purge or fabricated new event ID |
| Refund remains Pending or Redis cleanup unfinished | `Cancellations.CompletedAt`, `RetryAt`, `Attempts`, `LeaseCleanupAt`; refund worker and SQL/Redis availability | [Cancellation recovery](CANCELLATIONS.md): retain stable OrderId, admission ledger and inventory fences; never force-release sold seats or fabricate a second refund |
| Report remains Queued | Worker report scan, SQL locks/timeouts | A crash rolls back the claimed transaction; restart worker after dependency recovery. Failed jobs require a new request after fixing the cause |
| PDF fails | Matching Chromium installation, embedded fonts, memory, owner authorization | Reproduce with the PDF verifier; never expose an owner-independent download to bypass failures |
| Lost live seat update | Proxy affinity/Upgrade headers, Redis, authenticated group, rowversion | Reconnect and reload SQL-backed snapshot; a browser notification is not the booking authority |

No production deletion, real payment integration, backup restoration or firmware change was performed as part of this documentation milestone.

## Whole-event cancellation recovery

Use [the event cancellation guide](EVENT_CANCELLATIONS.md) and read-only `scripts/audit/event-cancellation-status.sql`. A cancelled event must remain closed while recovery runs. Upgrade all API/worker instances before accepting a cancellation; never roll back or delete the worklist/refund ledgers afterward. The monitor distinguishes prepared work from confirmed refunds, and the worker resumes automatically after restart.
