# Group booking verification — 2026-11-05

Verified application/test commit: **0017049**. Feature implementation began at **d1f6ce9**; subsequent fixes/tests are included in 0017049. All files, tools, caches, backups and native artifacts are under `E:\TicketFlow`.

## Successful gates

- [Verify 41987786317](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41987786317): 59 unit, 2 architecture and 72 integration tests, plus the separate real-browser SQL job. 20 Angular unit tests and 76 browser UI tests, lint, production build, formatting, audit and PDF verification passed.
- [API contract 41987786305](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41987786305): 37 documented operations, generated-client drift and baseline compatibility checks passed.
- [Compose 41987786322](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41987786322): real two-API proxy, SQL, Redis, RabbitMQ and worker workflows passed, including the new overlapping group journey. Direct SQL assertions and downloaded group-PDF raster/QR verification passed.
- Native Windows group journey passed after upgrading the local database: two overlapping two-seat groups returned one 201 and one 409; one order paid 70 JOD, sold exactly two seats, left four available, created one ticket and one notification, replayed the same order with reversed IDs and denied the other customer's access. [Sanitized native proof](groups/native-proof.json). No real QR/token is committed.
- The native downloaded group PDF passed the same one-page, embedded-font, bilingual-text, complete seat/amount and rasterized-QR checks. All four template fixtures passed, including ten maximum-length seats/tiers with maximum event and venue names. The initially overflowing group fixture was corrected before acceptance.

## Native deployment and historical data

The SQL2022 service initially stopped accepting its normal local connection. The user explicitly approved a service restart; the service hung in StopPending and was recovered with an elevated operation limited to the verified SQL2022 process. Normal SQL connectivity was restored. No SQL transport setting was changed.

A COPY_ONLY/CHECKSUM backup was taken on E: before applying `20261103084723_GroupBookings` over `VenueManagement`. The backfill check found **zero orders missing lines** and **zero incorrect SeatCount values**. Updated Release API and worker were started, the API reported Healthy, and the real native group workflow plus direct SQL assertions passed.

The initial Verify run on d1f6ce9 exposed two old receipt record-equality assertions comparing array references after the additive `seats` property. They now compare the complete nested response structurally; the booking/idempotency checks were not removed. All new group SQL tests already passed in that first run. Full verification was rerun and passed on 0017049.

## Scope and limits

Groups contain 1–10 distinct seats from one event and currency. Allocation, payment and expiry are atomic. One QR represents the whole group. Partial arrival/check-in, cancellation/refunds and group splitting are not part of this delivery. Existing security inventory/image vulnerabilities and the separate final review remain open; these correctness checks do not establish production readiness or load capacity.

See [behavior and deployment](../GROUP_BOOKINGS.md). Stop after this milestone as requested.
