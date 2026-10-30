# ADR 005: One seat per hold and SQL transaction boundaries

Status: accepted for the booking milestone. Date: 2026-10-30.

A hold reserves one seat and creates a pending order with a price snapshot. Multi-seat baskets would require ordered acquisition of several inventory locks and all-or-nothing semantics; they are deliberately outside this first flow.

Customer-scoped UUID idempotency keys bind to an operation and canonical request. Replays return the same order; changing the request returns a conflict. SQL transaction-owned application locks serialize identical keys without relying on process-local memory. The ledger currently retains keys indefinitely; cleanup must not permit an old successful payment to charge again.

The initial inventory strategy uses UPDLOCK/HOLDLOCK on the seat. The transaction creates Hold, Order and the idempotency record together. Payment runs outside the database transaction; finalization reacquires the seat lock and reloads the order before atomically selling inventory, consuming the hold and marking the order paid. Late provider results cannot overwrite a newer holder.

The simulator returns a deterministic order-based reference and has no financial side effects. Application-level compensation is tested but is not crash-safe for a real provider yet. Durable compensation/reconciliation is required before substituting a real payment adapter. This limitation is explicit; the project does not process real funds.

No public booking endpoint is exposed until authenticated ownership is wired. Store tests exercise the workflow directly; the concurrency milestone will add HTTP-level contention and alternative strategies.
