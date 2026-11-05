# Ticket admission verification — 2026-11-05

Verified application/test commit: **3346e07** (initial implementation **e38b7b6**). All project, tooling, cache, backup and native verification artifacts remain under `E:\TicketFlow`.

## Passing checks

- [Verify 41992484163](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41992484163): 59 unit, 2 architecture and 75 integration tests, plus the separate real-browser SQL job. 20 Angular unit and **80 browser UI tests**, formatting, lint, production build, audit and PDF verification passed.
- [API contract 41992483928](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41992483928): **41 operations**, regenerated client/spec and compatibility checks passed. Existing QR signatures and organizer validation semantics remain compatible.
- [Compose 41992483855](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41992483855): the complete two-API/proxy/SQL/Redis/Rabbit/worker stack passed, including the new real inspector journey and a direct SQL assertion of exactly one admission row. Existing booking, group, venue, PDF and telemetry workflows still passed.
- Native Windows: the real journey passed against the migrated SQL database and running API/worker. Two assigned inspectors concurrently confirmed the same paid group QR: **one Admitted, one AlreadyUsed**, one ledger row, two seats. Same-key retry returned Replay; a new request returned AlreadyUsed. Revoked assignment, user administration and financial endpoints rejected the inspector's still-valid token. [Sanitized proof](admission/native-proof.json).
- English desktop and Arabic mobile UI/image decoding, axe, horizontal overflow, reused-ticket refusal and uncertain-write stable-key retry passed. Synthetic camera video frames were decoded by the real jsQR library; media tracks ended after preview. Camera-permission denial offered the image/paste alternatives. Physical camera/low-light coverage is not claimed.

![Native group admission result, without a QR](admission/native-admitted-group.png)

![Arabic mobile admission confirmation](admission/admitted-ar.png)

## Deployment and test limitations

A COPY_ONLY/CHECKSUM SQL backup was saved on E: before applying `20261105075323_TicketAdmission`. It adds the admission table and restrictive order/operator foreign keys without changing paid bookings or signed tickets. Updated Release API/worker run locally; SQL readiness returned Healthy.

During local iteration a development hot reload reset one UI run, and a later native evidence-capture attempt hit the unchanged 10/minute authentication limiter on the second inspector's refresh. The failed trace identified HTTP 429; the limiter was not relaxed. Once the window cleared and application files remained stable, the final native journey passed in 8.6 seconds and the direct SQL assertion passed. CI uses isolated services and separates full-stack journeys with 60-second waits.

The decoder is pinned to jsqr 1.4.0, Apache-2.0, lazy-loaded; the Angular production third-party license output contains its license and is copied into the web image. The updated [dependency inventory](admission/dependency-inventory.json) records 178 unique NuGet package/versions and 651 npm entries, with no missing npm license declarations. Existing dated image vulnerability findings remain separate; no new production security/capacity claim is made.

## Accepted scope

Administrator-approved Inspector accounts plus venue assignment, current SQL authorization, event selection, camera/image/paste QR preview, one-time **whole-group** confirmation, persistent operator/time audit, recent event history, duplicate rejection, idempotent retry and immediate revocation. No offline entry, partial group entry, re-entry/undo or cancellation/refund operation was added. Database restores or ledger deletion require gate closure and reconciliation before admitting people again.

[Arabic setup and operational guide](../TICKET_ADMISSION.md). Stop after this requested milestone.
