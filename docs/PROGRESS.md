# Delivery ledger

| Milestone | State | Acceptance |
| --- | --- | --- |
| Version and license research | In progress | Official metadata retained; direct dependencies reviewed before use |
| Walking skeleton | Published, CI passed | Commit 1a75136; GitHub Actions run 41119105579 succeeded |
| Domain | Local checks passed | 31 domain tests; invariants, money equality, typed IDs and lifecycle |
| Data | Planned | Fluent mapping, migrations, seed, real SQL tests |
| Booking | Planned | Hold, expiry, simulated payment, idempotency |
| Concurrency | Planned | Three strategies, contested requests, zero duplicate sales |
| Cache | Planned | Cache-aside, outage behavior, measured latency |
| Messaging | Planned | Outbox/inbox, retries, DLQ, restart test |
| Real-time | Planned | Authenticated SignalR across two instances |
| Security | Planned | Rotation/reuse detection, policy/resource authorization |
| Observability | Planned | Logs, traces, health, resilience |
| Design brief | Approval gate | Stop before tokens and product screens |
| Design system and screens | Planned | Light/dark/RTL, screenshots reviewed |
| E2E and accessibility | Planned | Two-context race, axe, keyboard |
| CI and evidence | Incremental | Full checks, benchmarks and honest results |
| Final review | Planned | Correctness, security, accessibility, performance |

Local environment: Windows; no Docker daemon detected. Container-backed tests must run on a Docker-capable runner. This limitation is not a passing integration-test result.
