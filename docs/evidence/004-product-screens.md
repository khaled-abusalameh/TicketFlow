# Product screens — 2026-11-01

The owner approved The Box Office direction before implementation. Local project files, SDKs, caches and browser binaries are on `E:\TicketFlow`.

## Delivered

- Semantic light/dark tokens, self-hosted OFL fonts, original SVG poster graphics and icons, English/Arabic RTL, responsive navigation and `/styleguide`.
- Discover with debounced search and cursor pagination; event seating with 500 real controls, zoom, keyboard geometry and a native row/seat picker.
- Owner-scoped checkout with server-clock countdown, idempotent payment retry, clear expiry/conflict recovery and reduced-motion-aware confirmation. Payment is explicitly simulated.
- My Tickets with signed server QR payloads, preparing/ready states, printable ticket layout and authenticated receipt download.
- Organizer paid-gross/currency/tier reporting, daily chart with table alternative, draft creation/publication, queued CSV export and signed-ticket verification. Verification does not record one-time admission.
- Typed auth forms, safe internal return URLs, in-memory access tokens, HttpOnly refresh cookies, single-flight refresh and one retry per failed authorized request.

## Verification and its scope

Local Angular lint, 15 unit checks and production build passed. Playwright passed 66 checks: 56 product-screen combinations (7 screens × desktop/mobile × English/Arabic × light/dark), two styleguide checks and eight interaction/error flows. Screen checks run axe WCAG 2 A/AA and 2.1 AA rules, reject horizontal page overflow and catch browser/Angular runtime errors. This is automated evidence, not a claim of complete WCAG conformance or a manual screen-reader audit.

`web/e2e/fixtures.ts` supplies explicit browser-test data only. The two-context fixture race verifies the UI's winner/loser handling and payment path; it does **not** measure SQL concurrency. SQL ownership, report translation, signed-ticket tampering and authorization passed separately in [real-infrastructure run 41278774815](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41278774815). Earlier infrastructure/race experiments retain their original scope in evidence 003.

Screenshots are in [the design directory](../design/screenshots). Visual review found and corrected mobile seat-map overflow, duplicate conflict announcements, cramped mobile QR, initial heading focus framing, RTL numeric ratios and squeezed organizer table dates. The table now scrolls inside a named, keyboard-focusable region with a mobile hint.

## Dependencies and limits

The QR encoder is lazy-loaded; `qrcode` and `dijkstrajs` are explicit CommonJS build exceptions. No third-party font CDN or stock image requests are needed. A targeted `minimatch` 11.0.1 override fixes GHSA-g3hv-75wg-m249 in the three modern lint dependency paths; lint and build pass, and npm audit reports zero vulnerabilities at verification time. Audit results are time-dependent.

Production data always comes from the API. The worker's downloadable PDF is still a minimal payment receipt; the designed QR ticket uses browser print/Save PDF. A fully designed server-generated PDF, real-SQL browser race, proxy/Compose deployment, generated API client, Lighthouse/seat-map profiling and the remaining benchmark/mutation/load tools are tracked in PROGRESS.md. No production-capacity claim is made.
