# ADR 006: Default to SQL pessimistic inventory locking

Status: accepted; comparative performance measurements pending. Date: 2026-10-30.

`SqlBookingStore` exposes three explicit reservation modes over the same transaction and domain invariants. This switch is a deliberately plain `if`: three acquisition choices do not need a class hierarchy. Payment finalization always locks inventory, regardless of the reservation experiment.

* Pessimistic: UPDLOCK/HOLDLOCK serializes attempts on a seat, reading fresh inventory after acquiring the lock. It avoids wasted conflicting writes in a flash sale, but increases lock waits and must keep transactions short. It is the default correctness-first choice; it is not claimed to be the fastest without measurements.
* Optimistic: concurrent readers compete through SQL rowversion. A losing SaveChanges rolls the entire transaction back, including the provisional hold/order. It avoids up-front inventory locking but wastes work under contention. Deadlocks are returned as retryable expected outcomes rather than retried blindly.
* Redis TTL: SET NX with a ten-minute expiry provides a distributed hold lease. Conditional Lua deletion compares a unique hold token. SQL rowversion and the permanent sold fence remain authoritative: Redis eviction, restart, stale holders, and an expired lease must never permit a double sale. A failed SQL transaction releases its own Redis token; an outage leaves a bounded TTL. If Redis is unavailable this optional booking mode fails closed with a retriable result, while the default SQL strategy remains available.

All strategies use transaction-owned SQL application locks for request idempotency and customer scoping. Tests submit 256 concurrent store calls per strategy against real SQL/Redis and assert one hold and one order. HTTP contention and the 5,000-user/500-seat workload are separate pending acceptance tests, not inferred from these tests.
