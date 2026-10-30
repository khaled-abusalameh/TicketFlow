# Delivery ledger

| Milestone | State | Acceptance |
| --- | --- | --- |
| Version and license research | In progress | Official metadata retained; direct dependencies reviewed before use |
| Walking skeleton | Published, CI passed | Commit 1a75136; GitHub Actions run 41119105579 succeeded |
| Domain | Published, CI passed | 31 domain tests; commit 212f951; run 41119827746 succeeded |
| Data | Implemented; container CI pending | Fluent mapping, generated migrations, million-seat seed, 5 real SQL tests; initial CI found PKCS advisory, patched to 10.0.14 |
| Booking | Store/service implemented; container CI pending | Transactional hold, simulated payment, customer-scoped idempotency; 4 local application tests passed; 5 SQL workflow tests pending; API endpoints pending authentication |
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

The SQL evidence workflow was dispatched on commit bec0194. It captures actual plans and logical reads for three query pairs; no result is claimed before the run completes.
