# Partial seat cancellation verification — 2026-11-06

Initial implementation **21126c8**, browser/Arabic corrections **0ccf43e**, deployment documentation/formatting **e517963**, strengthened unequal-price/operator tests **7f7ce66**, and primary-seat resale fix/regressions **c7608db**. All source, tooling, caches, native services, backups and private artifacts remain under `E:\TicketFlow`.

## Native SQL and browser acceptance

The final live journey on c7608db passed in **1.2 minutes**, including the intentional 61-second rate-limit pause. Direct SQL assertions and remaining-PDF validation passed after this run. [Sanitized proof](partial-seat-cancellations/native-proof.json) records a paid two-seat booking where:

- A01 entered. The owner then selected only unused A02 in the confirmation dialog.
- A02 received one **35 JOD simulated refund**, its QR and individual PDF endpoint became invalid, and its chair was rebooked/paid under another order.
- A01 retained exactly its original QR. Both owner and administrator were refused when attempting to cancel this admitted seat.
- Repeating the A02 cancellation with the original key preserved one refund and amount; an unrelated customer received 404.
- The combined booking PDF after cancellation contained only A01. The printed-byte verifier confirmed one page, embedded fonts, selectable Arabic/English, the correct 35 JOD seat price and the exact original QR decoded from the rasterized PDF.
- Existing whole-refund, released-seat reuse and cancellation/admission race checks also passed.

Private PDF/QR/traces remain under `E:\TicketFlow\work\partial-native-resale`; no real signed ticket is committed. The native screenshot below contains no QR or credentials.

## Focused UI acceptance

**6 tests passed in 26.1 seconds**: existing whole cancellation and new individual cancellation, English desktop and Arabic mobile, confirmation/back, single target/price, entered-seat exclusion, uncertain-request retry with the same key, pending-to-confirmed polling, accessibility and horizontal overflow. All **20 Angular unit tests**, production build and lint passed. Arabic text and both review/receipt layouts were visually inspected. An Arabic encoding issue found during testing was corrected before this final run.

![Arabic seat confirmation](partial-seat-cancellations/review-ar.png)

![Arabic individual refund](partial-seat-cancellations/refunded-ar.png)

![English individual refund](partial-seat-cancellations/refunded-en.png)

![Native refund after another member entered](partial-seat-cancellations/native-refund.png)

## Server coverage and deployment

New SQL integration cases cover immediate target-QR rejection, remaining-ticket stability and admission, original seat price versus group total, dashboard retained revenue, fenced successor inventory, lost provider acknowledgement and restart/concurrent recovery, request-key conflicts across seats/full cancellation, scoped permissions, post-start customer refusal/operator allowance, legacy group admission, final-seat cancellation, and races with same-seat admission/full cancellation.

The additive migration `20261106075805_SeatCancellations` was applied with local API/worker stopped after a copy-only compressed/checksummed backup and successful RESTORE VERIFYONLY. Updated API/worker were restarted. The design-time EF connection variable needed explicit mapping to the native SQL connection; no SQL Server restart was necessary.

[Deployment and recovery](../PARTIAL_CANCELLATIONS.md) requires coordinated API/worker rollout because old binaries ignore the new ledger. The original order charge remains immutable; seat refund state controls eligibility and derived booking status. The dashboard subtracts completed seat refunds; CSV exports remain explicitly historical gross sales. Payments/refunds remain simulated. Offline entry, re-entry and real payment-provider integration were not started.

## Earlier CI on 7f7ce66

- [Verify 42186938876](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42186938876) passed: **61 unit, 2 architecture, 92 integration, 20 Angular and 88 mocked browser tests**, plus the separate browser/SQL job. Formatting, lint, production build, API drift and fixture PDF validation passed.
- [API contract 42186938836](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42186938836) passed: **46 operations**, generated client and compatibility checks.

The expanded full/partial browser journey initially exposed a Chromium response-body lifetime failure and the buyer's 30/minute booking limit. The fixture now reads durable refund state through the API and waits for a fresh rate-limit window between the full and partial scenarios. Production rate limits and refund behavior were not relaxed.

Repeated resale testing exposed the legacy unique paid-primary-seat index: refunding the original primary line could release inventory but block the next payment. PartialSeatResale replaces it with a lookup index; authoritative ownership remains the fenced seat row. Deterministic regression cases now complete payment after refunding both the original primary and a secondary seat. A second verified E: backup was taken before this migration.

Native resale migration 20261106083822 applied successfully; sys.indexes confirms IX_Orders_SeatId is non-unique. The final live run, direct SQL assertions and actual remaining-ticket PDF verification all passed after this migration. Backup E:\TicketFlow\data\TicketFlow-before-seat-resale-20261106.bak also passed RESTORE VERIFYONLY.

## Final code verification on c7608db

- [Verify 42189399327](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42189399327) passed all jobs: **61 unit, 2 architecture, 94 integration, 20 Angular and 88 mocked browser tests**, separate SQL/browser acceptance, formatting, lint, production build, drift checks and PDF validation. The two additional integration cases complete resale payment for the original primary and secondary seats.
- [API contract 42189399328](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42189399328) passed with **46 operations** and generated-client compatibility checks.
- [Compose 42189399367](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42189399367) passed on **c7608db**: the real two-API/proxy/SQL/Redis/RabbitMQ/worker stack, booking race, worker, venue/group/gate journeys, full and partial cancellations, direct SQL ownership/refund assertions, actual downloaded PDFs, telemetry and non-root checks.

All required final-code workflows are green. This requested milestone is complete; no subsequent business feature was started.
