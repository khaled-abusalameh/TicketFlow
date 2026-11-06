# Retention, cleanup and replay boundaries

**Current behavior:** expired holds are processed by the worker; sessions, report results, outbox/inbox and idempotency history have no scheduled cleanup. TTL cache expiration is not SQL cleanup. This guide defines a conservative proposed maintenance policy, not an installed job or an advertised finite idempotency window. Business/legal retention approval and implementation are prerequisites before deleting production data.

| Record | Proposed policy and eligibility | Required ordering / hazard |
| --- | --- | --- |
| Refresh families and credential hashes | Family has passed its fixed 30-day expiry, plus seven-day diagnostic grace | Delete credentials before their family in one bounded transaction. Keep consumed/replaced hashes throughout family lifetime so reuse detection can revoke the family; revocation alone is insufficient eligibility |
| Queued reports | Retain until processed or explicitly investigated | Never delete merely because CreatedAt is old; jobs can remain blocked and recover after restart |
| Ready/Failed reports and CSV | Proposed 30 days after terminal completion | There is currently **no CompletedAt**. Add it and a documented API expiry/404 contract before automating this rule; CreatedAt does not prove when processing completed |
| Unpublished outbox | Retain until delivered or explicitly reconciled | Never age-delete failed messages. Preserve payload, ID, attempt state and trace while diagnosing |
| Published outbox | Proposed archive after 90 days, subject to recovery/replay agreement | PublishedAt means broker confirmation, not all consumers complete. Require every intended projection complete, no retry/dead-letter backlog and a coordinated backup/replay horizon |
| Inbox receipts | Keep through the maximum broker retry/dead-letter, outbox archive and backup-replay horizon | Do not prune before replayable messages. Projection business keys are an additional fence, not permission to discard deduplication history |
| Idempotency records | Retain with the order; no expiry currently promised | Deletion can turn a retry into new work. Define a client-visible key lifetime and durable tombstone/rejection behavior before introducing TTL cleanup |
| Orders, holds, tickets, notifications, revenue facts | No automated deletion; define business/privacy policy first | Ticket/revenue projections and customer history reference order identities; deleting individual views can alter retries, downloads or reporting |
| Redis values | Existing short TTLs; rebuild from SQL | Seat cache is approximately two seconds with jitter, gated by authoritative event status. Event details now read SQL directly. Group-version counters are not necessarily TTL-bounded. Do not `FLUSHALL` as SQL or broker maintenance |
| Logs, exports and backups | Restricted storage and explicit incident/business policy | Compose log rotation is implemented; native logs, downloaded CSV/PDF files and backups are not automatically expired |

## Safe maintenance procedure

1. Run [read-only inventory](../scripts/audit/retention-status.sql) against the intended database and save aggregate counts on E:. Confirm current UTC time, environment, backup/restore readiness and no active incident/replay.
2. Select a single approved record class and fixed cutoff. Review candidates and dependency/foreign-key constraints. For messaging, enumerate all consumer identities and retained dead-letter/retry messages before setting any horizon.
3. Implement a separately reviewed bounded cleanup transaction with row limits, stable ordering, short lock timeout and concurrency checks. Recheck eligibility inside the transaction; never load whole tables into application memory or run an unbounded cascading delete.
4. Rehearse on an isolated restored database. Verify session reuse detection, idempotent booking/payment replay, duplicate-message delivery, ticket ownership and report expiry semantics. Record affected counts and abort/rollback conditions.
5. Execute only the approved batch and verify counts, lag and user-facing behavior. Keep an audit record without token hashes, customer details, CSV contents or ticket signatures.

The included SQL deliberately has **no DELETE statements**. On 2026-11-03 it ran successfully against the native development database and reported 37 refresh families, 126 credentials, six Ready reports and 639 published outbox rows, with no pending outbox rows at that instant. These are a dated local observation, not a cleanup action or production health guarantee.

## Recovery and replay

Keep original broker MessageId, consumer identity and domain OrderId when replaying a dead letter. Check the underlying exception, fix it, and replay a small inspected batch; confirm its projection and inbox transaction committed before continuing. Never generate new IDs to evade deduplication. Outbox republish after a crash is expected; SQL projection uniqueness and inbox receipts protect the duplicate delivery path.

A restored SQL backup can move inbox and idempotency state backward while RabbitMQ or an external provider retains later effects. Quiesce traffic/consumers, identify the common recovery point and reconcile before resuming. The simulated provider does not implement durable real-money reconciliation; that remains a production prerequisite. See [operations and backups](OPERATIONS.md).

## Admission ledger

Keep both `Admissions` and `SeatAdmissions` and their actor/request keys with the orders. Never prune or reset used-ticket state while tickets may still be presented. Restoring a backup or rolling back the admission migration can reopen consumed tickets: close entry, reconcile every post-backup admission and verify the ledger before resuming. Admission order/operator foreign keys are restrictive. No admission cleanup or undo endpoint is implemented.

## Cancellation ledger

Retain `Cancellations` with orders and admissions, including actor/request keys, refund references and pending recovery fields. Foreign keys are restrictive. Never delete a pending row or reset its retry identity; this can lose recovery or duplicate a future real-provider effect. Reasons are user-supplied account data and must not appear in telemetry or public evidence. See [cancellation recovery](CANCELLATIONS.md).

Retain SeatCancellations with original OrderSeats, refund IDs, actor/request keys, amounts and provider references for the full recovery horizon. Old APIs ignore seat cancellations; never roll back binaries or drop the ledger after accepting one. Restore requires admission and refund reconciliation before reopening.

## Event cancellation worklist

Retain EventCancellations and EventCancellationItems with their orders and full/seat refund histories. Their business keys protect fanout/restart idempotency. Never delete an unfinished item, reset a provider identity, or deploy old binaries that ignore event cancellation. See [event recovery](EVENT_CANCELLATIONS.md).
