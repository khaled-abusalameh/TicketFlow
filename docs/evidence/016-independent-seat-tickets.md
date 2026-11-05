# Independent seat ticket verification — 2026-11-05

Implementation began at **2f0ec79**; final application/test/docs update **9308e2e**. All project source, dependencies, caches, native services, backup and private verification output remain under `E:\TicketFlow`.

## Native acceptance

The real Windows SQL/API/Redis/RabbitMQ/worker/browser journey passed. Its [sanitized proof](independent-seat-tickets/native-proof.json) records:

- One paid two-seat order, two different seat-bound QR codes and two independent arrival times.
- Two inspectors racing one seat: one successful new admission and one AlreadyUsed result; a same-key retry returns Replay.
- The remaining seat stays Ready after the first admission, then enters separately. Direct SQL assertion confirms exactly two SeatAdmissions rows.
- A request key cannot be reused for another seat. Permission revocation takes effect even with the old token; inspectors cannot access administration or financial operations.
- Whole-order cancellation is refused after the first seat enters.
- Owner-only PDF downloads for each seat and the combined booking; wrong-owner and unknown-seat downloads return 404.

The printed-byte verifier passed for both individual PDFs and the two-page booking PDF: every page has embedded fonts, selectable Arabic/English, the correct seat/price and exactly its own decoded QR. Private native files remain at `E:\TicketFlow\work\seat-native-first`; they are not committed.

## UI and PDF review

Six focused browser tests passed: four gate cases plus English desktop and Arabic mobile independent-ticket cases, including download routing, live admission state, accessibility and overflow. All 20 Angular unit tests passed after updating the polling lifecycle expectation. Production build and lint passed.

Six generated PDF fixtures passed text/font/raster/QR verification, including a ten-seat bundle with ten unique QR pages and a maximum-length two-seat A4 bundle. The tenth page and long-label page were visually reviewed. Synthetic fixture output remains at `E:\TicketFlow\work\seat-tickets-pdf`.

Screenshots below use synthetic invalid signatures; the native gate result contains no QR. They were visually reviewed for layout and independent seat status.

![English independent tickets](independent-seat-tickets/independent-en.png)

![Arabic mobile independent tickets](independent-seat-tickets/independent-ar.png)

![Native single-seat admission](independent-seat-tickets/native-admitted.png)

## Compatibility and limits

SQL integration coverage checks old admitted groups remain used for every seat, unused legacy group codes require new downloads, legacy single-seat codes still work, and signatures cannot move between seats. Migration adds a new ledger and retains the old one. Native backup and migration completed before restarting the updated API/worker; readiness and the direct admission SQL assertion passed.

This feature does not add partial cancellation, offline admission, re-entry or a real payment provider. [Coordinated deployment, compatibility and recovery](../INDEPENDENT_TICKETS.md) are mandatory because old APIs do not read the new ledger. Existing security inventory findings remain separate work.

## CI on 9308e2e

- [Verify 42012989262](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42012989262) passed: **61 unit, 2 architecture, 88 integration, 20 Angular and 86 mocked browser tests**, plus the separate browser/SQL job, formatting, lint, production build and PDF checks.
- [API contract 42012989218](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42012989218) passed: **45 operations**, generated Angular client and compatibility checks.
- Final focused native UI rerun: **6 passed in 19.9 seconds** with the persistent local development server. An earlier rerun hit a stopped dev server; restarting it resolved the connection refusal without application changes.
- [Compose 42012989144](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/42012989144) passed on **9308e2e**: real two-API proxy/SQL/Redis/RabbitMQ/worker stack, booking race, worker delivery, venues, groups, independent seat admission, cancellations, direct SQL assertions, actual downloaded PDFs, telemetry and non-root checks.

All required workflows are green on the final application commit. This requested milestone is complete; no subsequent business feature was started.
