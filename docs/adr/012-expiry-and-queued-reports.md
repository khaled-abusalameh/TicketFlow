# ADR 012: expiry cleanup and queued revenue exports

Date: 2026-10-31. Status: accepted for the portfolio implementation.

## Decision

SQL remains authoritative for inventory expiry even if the cleanup worker is unavailable. A bounded sweep terminalizes expired holds and pending orders, taking the same seat-first lock as payment. It releases a seat only if that exact hold still owns it. A delayed cleanup therefore cannot remove a replacement reservation. State changes and the seat-change outbox message commit together.

Report requests enqueue an owner-scoped SQL job and return 202 with a status resource. The worker takes an update lock with READPAST, computes a bounded CSV and commits the complete download and Ready state together. A crash before commit leaves the job queued. Multiple workers skip a job already held by another worker. Downloads enforce ownership independently of status lookup.

The embedded [weekly query](../sql/weekly-revenue.sql) groups settled revenue facts into Monday UTC weeks, ranks events within each week/currency and calculates running gross per event/currency with window functions. Currencies never mix. Totals cover the selected half-open date window; this is gross paid sales, not net/refund accounting. The projection may lag the payment transaction.

## Trade-offs and verification

The report holds a transaction during generation, trading throughput for a simple durable claim/commit boundary. The date window is limited to 366 days, query execution to 30 seconds and export to 10,000 rows. Larger workloads should use leases and streamed object storage. CSV titles are quoted and formula-prefixed input is neutralized. Report retention and cleanup remain deployment work.

The worker currently establishes broker/Redis connections before starting all loops; a startup failure delays cleanup and report processing. Inventory correctness does not depend on the sweep, but operations should monitor its lag. Independently hosted maintenance loops are a future separation if availability requirements demand it.

Real-SQL tests cover exact-boundary expiry, repeated cleanup, successor-hold protection, weekly ranking, currency/organizer isolation, cumulative totals, CSV escaping and owner-scoped 202/status access. These tests are part of normal CI; large benchmark/load experiments stay opt-in.
