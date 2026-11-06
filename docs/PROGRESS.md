# Delivery ledger

The owner approved [The Box Office design brief](design/BRIEF.md) on 2026-11-01. Tokens, styleguide and seven product screens are implemented with API clients and explicit failure states. See [screen evidence](evidence/004-product-screens.md); deployment and the broader final acceptance work remain pending.

| Milestone | State | Acceptance |
| --- | --- | --- |
| Version and license research | Inventory delivered 2026-11-03 | Resolved dependencies, licenses and actual package/image scans; open findings in [security inventory](SECURITY_INVENTORY.md) |
| Walking skeleton | Published, CI passed | Commit 1a75136; GitHub Actions run 41119105579 succeeded |
| Domain | Published, CI passed | 31 domain tests; commit 212f951; run 41119827746 succeeded |
| Data | Published, CI passed | Fluent mapping, generated migrations, million-seat seed, 5 real SQL tests; PKCS advisory patched to 10.0.14; SQL evidence run 41121566565 passed |
| Booking | Store and HTTP checks passed | Owner-scoped transactional hold/payment, idempotency and simulated provider; HTTP checks in run 41127479928 |
| Concurrency | Three store strategies and bounded HTTP load checked | Run 41122900765 races SQL locking/rowversion/Redis TTL; run 41127638403 covers 5,000 customers/500 seats at max 256 in-flight requests |
| Cache | Components and real-Redis tests passed | Run 41124405246: versioned invalidation, two-instance stampede protection, actual server outage fallback; 500-seat median 3.0321ms SQL → 1.0260ms cache (sequential lab) |
| Messaging | Published, real-broker tests passed | Commit 8fee4dd, run 41125144024: outbox/inbox, all three idempotent projections, delayed retry/DLQ, actual child-worker kill and redelivery passed |
| Real-time | Two-host tests passed | Commit 78cc460, run 41126202073: authenticated viewers on separate hosts share Redis broadcasts; anonymous negotiation rejected; Compose/proxy delivery and race verified in evidence 009 |
| Security | Published, attack tests passed | Commit cb24a2f, run 41127479928: JWT attacks, rotation/reuse, ownership/IDOR, rate limits, conditional GET and authenticated HTTP contention passed |
| Observability | Trace/readiness/resilience checks passed | Run 41129057016: structured logging, broker trace propagation, dependency readiness and Polly provider budgets |
| Expiry and revenue exports | Real-SQL/API checks passed | Commit 798ee0c; run 41130205076: successor-safe expiry, window query, currency isolation, CSV and owner-scoped 202/status |
| Design brief | Approved 2026-11-01 | Concrete concept, palette/contrast, bilingual typography, scales, motion and five reference descriptions |
| Design system and screens | Implemented | Seven screens, light/dark, EN/AR RTL, desktop/mobile screenshots |
| E2E and accessibility | UI checks and real-SQL browser race passed separately | 68 local browser checks including 58 axe screens and two print checks; real Kestrel/SQL browser job passed in run 41280172593 |
| Native local worker workflow | Verified 2026-11-01 | Real payment simulation → RabbitMQ worker → Ready QR/notification; live second-browser seat update; organizer CSV; [evidence 005](evidence/005-local-worker.md) |
| Docker / Compose | Built and verified on Linux CI; local firmware blocker | Two APIs, Redis 8, worker, SQL, RabbitMQ, SSR, Nginx and telemetry; distinct-backend authenticated browser delivery; [evidence 006](evidence/006-compose.md) |
| Bilingual ticket PDF | Verified 2026-11-02 | Embedded Arabic/English fonts, owner-only ready-ticket download, signed QR decoded from actual native and Compose PDFs; [evidence 007](evidence/007-ticket-pdf.md) |
| API documentation and contract evolution | Verified 2026-11-02 | All 22 operations, Development-only Scalar/JWT, generated Angular client used by the app, server/spec/client drift and semantic breaking-change CI; [evidence 008](evidence/008-api-contract.md) |
| Live seat race and GIF | Verified 2026-11-03 | Two API backends, one SQL-paid winner, owner-only worker ticket, masked real checkpoints; [evidence 009](evidence/009-live-race.md) |
| Named measurement tools | Verified 2026-11-03 | Stryker/BenchmarkDotNet/k6, mutation-driven tests, measured cache allocation fix, native and Compose load evidence; [evidence 010](evidence/010-measurements.md) |
| CI and evidence | Incremental | Full checks, benchmarks and honest results |
| Venues, halls and permissions | Verified 2026-11-03 | Administrator approval, scoped managers/organizers, revisioned layouts, interval checks and preserved event seats; [evidence 012](evidence/012-venue-management.md) |
| Final review | Planned | Correctness, security, accessibility, performance |

Previously verified application/test code: **ad4825d**, with mutation configuration **5d9fc08**. [Verify 41588132618](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132618) passed **117 backend checks** (58 unit, 2 architecture, 57 integration), **one additional real-browser SQL check**, **19 Angular unit checks**, **68 browser UI checks**, lint/build/format, PDF checks and npm audit. [API contract 41588132619](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132619) and [Compose 41588132663](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132663) passed. The benchmark/k6 jobs passed in [41588235244](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588235244); the corrected isolated mutation gate passed in [41588594282](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588594282). See [measurement evidence](evidence/010-measurements.md) for the initial configuration failure, raw results and unfavorable latency tails. Earlier milestones remain preserved in their evidence files.

Local environment: Windows; no Docker daemon and firmware virtualization reported disabled. Native SQL Server, isolated RabbitMQ/Redis, API and worker run on E:, with a passing real-browser delivery workflow. [Local runbook](LOCAL_WINDOWS.md). Native Redis remains the archived Windows 3.0.504 port; Redis 8.10.3 was separately verified in the complete Compose stack on GitHub. Windows Compose startup still needs virtualization and an engine with its storage on E:; [container runbook](COMPOSE.md).

The SQL evidence workflow passed on commit bec0194. Actual plans, logical reads and equivalent row results are retained in docs/evidence/sql-bec0194. The README links to methodology and limitations.

The 5,000-customer/500-seat TestServer experiment passed in run 41127638403 on cb24a2f with 500 paid winners and zero duplicate sales. Maximum in-flight requests was 256; a separate bounded k6/Compose experiment is now retained in evidence 010; sustained deployment capacity remains unestablished.

## Work after design approval

1. Tokens, `/styleguide` and all seven product screens are implemented. Continue measured seat-map responsiveness, Lighthouse and a manual screen-reader review; automated axe is not full accessibility certification.
2. Customer ticket/notification reads, downloads, signed QR, designed server-generated bilingual PDF and organizer KPIs/tier data are implemented. Pricing/discount Strategy remains pending, with evidence required for the problem it solves. The browser ticket remains separately printable.
3. API v1 response metadata/examples, Development-only Scalar with JWT, the generated Angular client, checked-in specification and breaking-change/drift CI are delivered. See the [integration and versioning guide](API.md); future breaking changes require a separate supported API version.
4. Dockerfiles/Compose, repeatable migrations/seed, generated secrets, image digests, readiness and authenticated cross-API SignalR through Nginx are delivered and verified on Linux CI. Local Windows execution remains blocked by firmware virtualization and the missing engine; configure its storage on E: before use.
5. Delivered: the masked race GIF and live two-buyer test now cover distinct APIs through Nginx, SQL ownership, cross-owner denial, SignalR Sold delivery and the real worker ticket. The test exposed and fixed delayed-notification polling. Native and complete Compose checks passed; see [evidence 009](evidence/009-live-race.md).
6. Delivered: actual Stryker.NET, BenchmarkDotNet and k6 runs, raw evidence, reproduction and limitations. Mutation score improved from 65.04% to 79.65%; measured direct UTF-8 cache decoding reduces managed allocation by roughly 45%. Native and real Compose k6 workloads passed booking/SQL correctness gates, with mixed latency results explicitly retained. See [evidence 010](evidence/010-measurements.md).
7. Delivered: resolved dependency/license inventory, actual package and eight-image vulnerability scans, pattern/problem/downside matrix, system/code/sequence/data diagrams, operations and retention/replay guides, and validated read-only SQL diagnostics. PDF audit tooling patched. Image findings remain open and block a production-clean claim; see [evidence 011](evidence/011-operational-inventory.md). Real-provider compensation and automated retention remain explicit prerequisites, not implemented features.
8. Perform the requested strict final review and fix findings before claiming completion. Update README with actual screenshots, GIF, test pyramid and measured results only.

All repository, tooling, cache and temporary project artifacts are maintained under `E:\TicketFlow`. Changes are committed and pushed incrementally to the private GitHub repository.


## User-requested venue administration milestone — 2026-11-03

Implemented theatre/venue and revisioned hall management, administrator-approved global roles, per-venue assignments, current-database authorization, immutable event seat/price snapshots, overlap prevention, audit, and bilingual management screens. The nominated existing local account was promoted without changing its password. Public organizer self-registration and unrestricted free-form event creation are disabled; [migration details](VENUE_MANAGEMENT.md#api-and-client-migration).

The new SQL tests and browser tests passed in [Verify 41599503360](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41599503360); [API contract 41599503335](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41599503335) passed. Native administrator → manager → organizer verification passed with real SQL and HTTP. Latest code **c6d4039** passed [Verify 41603270754](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270754), [API contract 41603270798](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270798) and [Compose 41603270729](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270729): 125 backend, 19 Angular and 73 UI checks, plus real SQL/browser and complete container journeys. Native layout, permissions and booking/PDF checks also passed. See [evidence 012](evidence/012-venue-management.md).

Group reservations, ticket-inspector/check-in accounts, cancellation/refunds and pricing sections are separate milestones. Stop after this venue/permissions milestone as requested. Existing image vulnerabilities and the separate strict final review remain open.

## User-requested group booking milestone — 2026-11-05

Delivered 1–10 seats in one atomic reservation/payment, shared expiry, complete checkout/ticket lines, one group QR and bilingual PDF, deterministic retry, per-seat realtime updates, seat-count dashboard totals and a backfilled OrderSeats migration. Verify, API contract and complete Compose passed on **0017049**; native upgrade/backfill and real overlapping-group payment/worker/PDF verification also passed. [Evidence 013](evidence/013-group-bookings.md) · [Usage and deployment](GROUP_BOOKINGS.md).

SQL2022 connectivity was restored following the explicitly approved restart. Local updated API/worker are running on E:. This milestone is complete; stop here. Inspector/check-in, cancellations/refunds and group splitting remain separate work.

## User-requested inspector / one-time admission milestone — 2026-11-05

Delivered administrator-approved Ticket inspector accounts and scoped venue assignments, `/gate` camera/image/paste QR inspection, explicit whole-group entry confirmation, one immutable SQL admission per order, duplicate/retry outcomes, operator/time history and transactional revocation checks. Final application/test code **3346e07** passed Verify, API contract and complete Compose. Native concurrent inspector confirmation and direct SQL ledger assertions passed. [Evidence 014](evidence/014-ticket-admission.md) · [Arabic account setup and operating guide](TICKET_ADMISSION.md).

The local additive migration was applied after an E: backup; updated API/worker and Angular application are available. This milestone is complete; stop here. Cancellation/refunds, partial arrivals, ticket splitting and re-entry remain separate tasks.


## 2026-11-05 — Cancellation, simulated refunds and seat release complete

Whole-group cancellation is available in **My bookings / حجوزاتي**, with a mandatory reason, a review/confirmation step and a persistent receipt. Owners cancel before event start; administrators and current scoped venue managers/event organizers can cancel unused orders later. Inspectors cannot cancel other customers' bookings. Any recorded admission blocks cancellation for everyone, including administrators.

Paid orders enter RefundPending and immediately lose admission/PDF eligibility. A durable simulator refund processor acknowledges the full amount before atomically cancelling the order and releasing every owned seat. Failed/uncertain acknowledgements retry safely after process recovery; Redis cleanup compares original ownership tokens. Unpaid bookings cancel without a refund. Seat-map rowversions allow confirmed refund releases while rejecting stale notifications. Old paid projections cannot restore cancelled-ticket access.

Final tested code **790117c**, following implementation **921d755 / 7ebe9c1**: [Verify 42001625475](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625475), [API contract 42001625470](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625470) and [Compose 42001625488](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625488) all passed. Counts: 61 unit, 2 architecture, 84 integration, 20 Angular and 84 browser tests, plus real SQL/browser and full-stack workflows. The API now documents 44 operations.

Native backup/migration and updated API/worker are running. A real two-seat refund, seat rebooking, old QR/PDF rejection, customer/admin refusal after entry and cancellation/admission race passed; SQL verified the ledgers directly. [Evidence](evidence/015-cancellations.md) · [Permissions, policy and recovery](CANCELLATIONS.md).

**This milestone is complete; stop here.** Payment and refund remain simulated. Real provider integration, partial-group cancellation/refund, partial arrivals and admission undo/re-entry are separate work and were not started.

## Independent seat tickets — 2026-11-05

Each seat now has its own signed QR, bilingual PDF and admission state within the same booking/payment. Group members enter independently, with duplicate prevention and per-seat history. The order download bundles one page per seat. Legacy admitted groups remain used; unused old group codes require downloading new seat tickets. Any admitted seat prevents whole-order cancellation.

Native upgrade, concurrent gate/browser acceptance, SQL assertions and actual individual/bundle PDF verification passed. [Evidence 016](evidence/016-independent-seat-tickets.md) · [User flow, compatibility and coordinated deployment](INDEPENDENT_TICKETS.md). This supersedes the earlier whole-group QR and partial-arrival limitations; partial cancellation, re-entry and real payments remain separate work.

Final application commit **9308e2e** passed Verify **42012989262**, API contract **42012989218** and full Compose **42012989144**. Counts: 61 unit, 2 architecture, 88 integration, 20 Angular and 86 mocked browser tests, plus separate SQL/browser and full-stack journeys. The contract documents 45 operations. Local API, worker and Angular are running; all source and private evidence remain on E:. **Requested milestone complete; stop here.**

## Individual paid-seat cancellation — 2026-11-06

Delivered selection/review of one paid seat, immutable-price simulated refund, immediate target-QR/PDF invalidation, durable retry and fenced release after acknowledgement. Other tickets keep their QR and remain usable, including when another group member has already entered. The entered seat itself is never cancellable, including by administrators; legacy admitted groups protect every seat. Full and individual cancellation cannot overlap, and cross-seat/cross-operation request-key reuse conflicts.

The native UI/API/SQL journey, direct ledger/inventory assertions and remaining-ticket PDF verification passed. English/Arabic confirmation, uncertain retry and recovery UI checks passed. Additive migration/verified E: backup completed; updated services are running locally. [Evidence 017](evidence/017-partial-seat-cancellations.md) · [Policy, API and coordinated rollout](PARTIAL_CANCELLATIONS.md). This supersedes previous partial-cancellation limitations. Real payments, re-entry and offline admission remain separate work.

Final application/test commit **c7608db** passed Verify **42189399327**, API contract **42189399328** and complete Compose **42189399367**. Counts: **61 unit, 2 architecture, 94 integration, 20 Angular and 88 mocked browser tests**, plus separate SQL/browser and full-stack workflows; 46 documented operations. PartialSeatResale fixes the historical paid-primary-seat index so both primary and secondary refunded seats can be sold again, with deterministic regression coverage. Final native journey (including rate-limit pause), direct SQL and remaining-ticket PDF checks passed after both migrations. **Requested milestone complete; stop here.**

## Whole-event cancellation — 2026-11-06

Implemented pre-start cancellation, transactional sales/admission closure, durable remaining-refund fanout, current scoped management permissions and bilingual progress monitor. Native SQL/browser flow passed: 70 JOD original group, 35 already refunded, 35 remaining refunded exactly once; unpaid hold cancelled, inventory released, all old QR/PDF/sales/payment paths closed. SQL assertions passed. [Guide](EVENT_CANCELLATIONS.md) · [Evidence](evidence/018-event-cancellations.md). Final CI verification is recorded in the evidence file. Stop after this milestone.

Final application/test commit **7dd87c5** passed [Verify 42197708116](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708116), [API contract 42197708056](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708056), and [Compose 42197708098](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708098). Counts: **61 unit, 2 architecture, 103 integration, 20 Angular and 91 mocked-browser checks**, plus real SQL/browser and full-stack journeys. **49 API operations.** Native Release services run the final code; health and direct SQL assertions passed. All work remains on E:. **Requested event-cancellation milestone complete; stop here.**
