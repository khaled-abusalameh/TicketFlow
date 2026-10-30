# Delivery ledger

| Milestone | State | Acceptance |
| --- | --- | --- |
| Version and license research | In progress | Official metadata retained; direct dependencies reviewed before use |
| Walking skeleton | Published, CI passed | Commit 1a75136; GitHub Actions run 41119105579 succeeded |
| Domain | Published, CI passed | 31 domain tests; commit 212f951; run 41119827746 succeeded |
| Data | Published, CI passed | Fluent mapping, generated migrations, million-seat seed, 5 real SQL tests; PKCS advisory patched to 10.0.14; SQL evidence run 41121566565 passed |
| Booking | Store/service CI passed; HTTP pending | Commit faec2d9, run 41122062849: transactional hold, simulated payment, idempotency and 256 contested SQL calls; API endpoints pending authentication |
| Concurrency | Store tests passed; HTTP/load pending | Commit 2f0cb2a, run 41122900765: 256 contenders for each SQL locking/rowversion/Redis TTL strategy, one winning hold/order; stale Redis owner and TTL tests passed |
| Cache | Components and real-Redis tests passed | Run 41124405246: versioned invalidation, two-instance stampede protection, actual server outage fallback; 500-seat median 3.0321ms SQL → 1.0260ms cache (sequential lab) |
| Messaging | Published, real-broker tests passed | Commit 8fee4dd, run 41125144024: outbox/inbox, all three idempotent projections, delayed retry/DLQ, actual child-worker kill and redelivery passed |
| Real-time | Two-host tests passed | Commit 78cc460, run 41126202073: authenticated viewers on separate hosts share Redis broadcasts; anonymous negotiation rejected; Compose/proxy validation pending |
| Security | Published, attack tests passed | Commit cb24a2f, run 41127479928: JWT attacks, rotation/reuse, ownership/IDOR, rate limits, conditional GET and authenticated HTTP contention passed |
| Observability | Implemented; trace/readiness CI pending | Structured logs, trace propagation, liveness/readiness, metrics and Polly provider budgets; local resilience checks passed |
| Design brief | Approval gate | Stop before tokens and product screens |
| Design system and screens | Planned | Light/dark/RTL, screenshots reviewed |
| E2E and accessibility | Planned | Two-context race, axe, keyboard |
| CI and evidence | Incremental | Full checks, benchmarks and honest results |
| Final review | Planned | Correctness, security, accessibility, performance |

Local environment: Windows; no Docker daemon detected. Container-backed tests must run on a Docker-capable runner. This limitation is not a passing integration-test result.

The SQL evidence workflow passed on commit bec0194. Actual plans, logical reads and equivalent row results are retained in docs/evidence/sql-bec0194. The README links to methodology and limitations.

The 5,000-customer/500-seat TestServer experiment passed in run 41127638403 on cb24a2f with 500 paid winners and zero duplicate sales. Maximum in-flight requests was 256; network/proxy/Compose capacity remains unmeasured.
