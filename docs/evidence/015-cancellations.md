# Cancellation and refund verification — 2026-11-05

Application implementation: **7ebe9c1** (initial **921d755**); final browser fixture correction: **790117c**. All source, tooling, caches, backups and native artifacts remain under `E:\TicketFlow`.

## Verified checks

- [Verify 42001625475](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625475): all backend, frontend and separate browser/SQL jobs passed. **61 unit, 2 architecture, 84 integration** tests; **20 Angular tests and 84 mocked browser journeys**. Formatting, lint, production build, PDF checks and dependency audit passed.
- [API contract 42001625470](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625470): **44 operations**, generated Angular client and compatibility checks passed.
- [Compose 42001625488](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42001625488): final tested commit **790117c** passed the real two-API/proxy/SQL/Redis/RabbitMQ stack, all booking/group/venue/gate/cancellation journeys, direct SQL assertions, downloaded PDF checks, telemetry and non-root checks. The preceding application commit 7ebe9c1 also passed Compose 42000580242.
- Native Windows: cancellation journey **passed in 8.6 seconds**, then its direct SQL assertions passed. A separate native venue/role regression passed in **7.7 seconds** after correcting browser response handling.
- Final bilingual UI run: four tests passed in **13.5 seconds**, covering English desktop, Arabic mobile, confirmation/back, accessibility, overflow, uncertain-request stable-key retry, pending refund display and admitted-ticket refusal. Final Angular production build passed.

## Real SQL/browser outcome

[Sanitized native proof](cancellations/native-proof.json):

- A paid two-seat group was cancelled with a **70 JOD simulated full refund** and one completion/reference.
- Repeating the original request returned the same refund reference.
- Both released seats were booked and paid again under a new order.
- The old QR and old PDF endpoint returned **404**.
- After admission of the replacement booking, both customer and administrator cancellation returned **409**; there was no cancellation ledger row for that admitted order.
- An unrelated customer cancellation returned **404**.
- Concurrent cancellation/admission on a further two-seat group produced exactly one winner (**admission** in this native run). SQL confirmed no order had both ledgers.

The nine SQL cancellation tests additionally cover all three reservation strategies, owned Redis-token cleanup, fence safety, refund acknowledgement loss followed by recovery through a new processor instance, concurrent claims, current role/venue revocation, customer cutoff at event start, scoped operators, payment races and delayed paid projections. A failed acknowledgement keeps sold inventory reserved and admission disabled; recovery records one logical refund and releases all seats.

![Native simulated refund receipt](cancellations/native-refund.png)

![Arabic mobile refund receipt](cancellations/refunded-ar.png)

[English UI screenshot](cancellations/refunded-en.png).

## Deployment and limits

The native COPY_ONLY/COMPRESSION/CHECKSUM backup is `E:\TicketFlow\data\TicketFlow-before-cancellations-20261105.bak`. Migration `20261105084155_BookingCancellations` was applied, updated Release API/worker started, and SQL readiness returned Healthy. The additive table preserves order values 0–3; RefundPending is appended as 4.

An early browser test lost its transient response body during navigation. The correction verifies the successful write response, reads the authoritative persisted result through the API, and still verifies the UI and direct SQL outcomes. The same issue appeared in the existing venue creation fixture and was fixed/verified without relaxing application checks. The original provider-reference unit regression was updated to require the new RefundPending transition. No limiter, authorization or admission invariant was weakened.

**All money movement is simulated.** No real provider, real-money refund, partial-group cancellation or admission undo is implemented. Historical gross CSV exports remain gross-sales snapshots, not net-refund statements; the live organizer dashboard excludes confirmed refunds. Recovery/permissions are documented in [CANCELLATIONS](../CANCELLATIONS.md).
