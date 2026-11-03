# Venue management and permissions — 2026-11-03

## Delivered

Administrators approve registered accounts; venue managers maintain their assigned theatres, revisioned halls and organizer assignments; organizers allocate events only in approved active halls. Event seats/prices are copied at creation, overlapping hall intervals are rejected, and later layout edits preserve existing inventory. The nominated existing local account is now an administrator, with its password unchanged. [Operator/user guide](../VENUE_MANAGEMENT.md) · [ADR 013](../adr/013-venues-and-scoped-permissions.md).

Public registration cannot grant Organizer. Current SQL permissions govern organizer and management requests, including stale-token revocation. The former free-form event endpoint deliberately returns 409 and is deprecated; this is an authorization/business-behavior migration despite schema compatibility passing. No public bootstrap endpoint or default real-user password was added.

## Automated verification

Application/test code **c6d4039** passed [Verify 41603270754](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270754) and [API contract 41603270798](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270798). The preceding layout commit's retained logs independently confirm the same test totals:

- **125 backend checks**: 58 unit, 2 architecture, 65 integration, plus the separate real-browser SQL concurrency job.
- **19 Angular unit checks**, **73 browser UI checks**, lint, production build, backend format/build, PDF fixture checks and npm audit.
- Eight new SQL cases cover public privilege escalation, per-venue scope, manager restrictions, concurrent interval allocation, immutable snapshots, stale revisions, archival, role revocation/audit and invalid dimensions.
- Five management browser cases cover English/Arabic at desktop/mobile sizes, light desktop/dark mobile, axe checks, no horizontal overflow, bounded keyboard-scrollable account lists, compact controls and the customer-only access explanation.
- OpenAPI contains **36 operations**; generated-client/spec/server drift checks pass.

[Compose 41603270729](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41603270729) **passed** on the same code: the two-API seat race, real worker/ticket journey, new administrator/manager/organizer journey, direct SQL winner assertion, actual downloaded PDF/QR check, repeatable migrations/seed, Redis 8, telemetry and non-root application checks.

## Native proof on E:

The real administrator → manager → organizer journey passed against the native API and SQL: approve roles through the UI, assign a manager, create a six-seat hall, assign an organizer, create/publish an event through the UI, and verify scope/revocation against HTTP. Updating the hall to 12 seats left the published event at six. [Sanitized assertions](venues/native-proof.json).

The separate actual booking/worker journey passed: one paid simulated booking, Ready ticket, notification, live Sold delivery and organizer CSV with 35 JOD. The downloaded PDF passed the existing checker: one page, embedded fonts, Arabic/English text, correct seat/amount and a rendered QR matching the signed API payload. [Sanitized worker summary](venues/native-worker-proof.json) · [PDF checker output](venues/native-pdf-check.txt). Private ticket bytes, QR payloads, credentials, cookies and traces are deliberately excluded from committed evidence.

The native migration/bootstrap and all project source, builds, tools installed for this work, caches and outputs remain on `E:\TicketFlow`. Existing bundled Poppler is only executed as a read-only tool. Native Docker remains unavailable; Linux Compose is separate verification.

## Visual review

[English desktop](venues/venues-en-desktop.png) and [Arabic dark mobile](venues/venues-ar-mobile.png) use synthetic UI fixtures. [Native hall administration](venues/native-venue-admin.png) is a cropped screenshot of the actual live workflow, with membership email fields masked. The large account-list/expanded sidebar issue discovered during visual review was corrected and checked with 50 synthetic accounts and keyboard accessibility.

## Failures found and resolved

The first SQL/Compose run exposed reuse of one EF-owned Money instance across several copied seats; each seat now gets its own owned price instance. Axe found a language-toggle accessible-name mismatch, which was corrected. The live test's select locators now use accessible combobox roles, and its post-create assertion reads persisted organizer state rather than a browser response body that can be discarded during development reloads.

A later Compose run completed the new role journey but failed PDF validation because the worker fixture title contained a Unicode replacement character introduced during editing. The fixture was repaired; the existing strict PDF check was retained, and the native PDF/QR check passed again. All application/test source was checked for invalid UTF-8 and replacement characters. No permission, accessibility, concurrency or PDF gate was disabled to make the runs pass.

## Boundaries

Layouts are rectangular, one section per hall, 1–26 rows and 1–40 seats per row. The UI preview is explicitly partial. Draft events reserve their interval; automatic draft expiry, flexible aisles/multiple priced sections, group orders, dedicated check-in staff and paid cancellation/refunds remain separate milestones. Existing global-role/venue-grant distinctions and list limits are documented in the user guide. Earlier container vulnerability findings and the broader final production review remain open; this feature is not a production-security approval.
