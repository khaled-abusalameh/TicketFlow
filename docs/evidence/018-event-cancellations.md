# 018 — Whole-event cancellation

Implemented on 2026-11-06, following independent seat refunds. [Operating guide](../EVENT_CANCELLATIONS.md).

## Native SQL and real browser

The API/worker Release build and Angular application ran from E:\TicketFlow with SQL2022, Redis and RabbitMQ. Additive migration 20261106091847_EventCancellation followed a COPY_ONLY/CHECKSUM backup and successful RESTORE VERIFYONLY. The existing local database was retained.

The real browser scenario created an approved fixture manager, a published hall event, one 70 JOD paid two-seat group and an unpaid hold. It first refunded one seat (35 JOD), then cancelled the entire event from the confirmation screen. It verified:

- Remaining 35 JOD refunded; the total confirmed refunds remained 70 JOD.
- Same-key POST replay returned the existing job; only one event cancellation and two original seat refund identities existed.
- No whole-refund ledger was created for the paid partially refunded group.
- The unpaid hold cancelled without a financial refund.
- New holds/payment, admission, old PDF download and public catalog reads were closed.
- All event inventory was released and every work item prepared; direct SQL assertions passed.
- The monitor reached Completed for both bookings.

[Sanitized proof](event-cancellations/event-cancellation-proof.json) · [Native monitor](event-cancellations/event-cancellation-live.png)

## UI and automated checks

English desktop and Arabic 390px mobile confirmation, stable request-key retry after 503, processing/completion, scope denial and admitted-event refusal passed browser checks. Both language views passed axe and horizontal-overflow assertions; screenshots were visually inspected. The evidence contains fixture data and no usable QR, tokens, passwords or real customer cancellation reasons.

[English processing](event-cancellations/event-cancellation-en-processing.png) · [Arabic completed](event-cancellations/event-cancellation-ar-completed.png)

.NET build and 14 local non-container integration checks, including bilingual PDF rendering, passed. Angular lint/build and 20 unit checks passed. SQL tests cover current scope, actor revocation after acceptance, admission/payment races, whole and partial refund reuse, lost acknowledgement recovery and concurrent preparation. Additional final checks cover separate currency totals, cross-event key collision, empty-event completion and zero-price seat acknowledgement.

Final application/test code: **7dd87c5**, following implementation **4847eba** and end-to-end coverage **aa711b2**.

- [Verify 42197708116](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708116) passed: **61 unit, 2 architecture, 103 integration, 20 Angular and 91 mocked-browser checks**, plus the separate real SQL/browser job, build/lint/format and PDF validation.
- [API contract 42197708056](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708056) passed: **49 operations**, generated-client drift and compatibility checks.
- [Compose 42197708098](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42197708098) passed: complete stack, repeatable migration, two API instances, real event-cancellation browser scenario, direct SQL assertions, PDF verification and telemetry.

The first implementation also passed Verify 42194994318, API contract 42194994234 and Compose 42194994391. The final native journey was repeated against updated Release binaries; direct SQL assertions passed again. A final scope regression proves unassigned actors receive 404 for both whole and seat cancellation after event closure, without learning its cancellation state. The real full-stack event-cancellation scenario is now part of Compose CI, with the production auth rate-limit interval respected between scenarios.

All financial operations remain simulated. In-flight real-provider compensation and reconciliation, external notifications, cancellation reversal and hall-schedule release are outside this milestone. No production-money or load claim is made.
