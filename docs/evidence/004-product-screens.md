# Product screens — 2026-11-01

The owner approved The Box Office direction before implementation. Local project files, SDKs, caches and browser binaries are on `E:\TicketFlow`.

Final code for this milestone: `c594f78c4239498b5c2d5e53186bc97966b1efe7`. [CI run 41281121188](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41281121188) passed all three jobs: backend, frontend and real-browser SQL. Totals: 90 backend checks, one separate SQL/browser check, 16 Angular unit checks and 68 browser UI checks. Lint, build, formatting and npm audit passed. See [the screen review index](../design/SCREEN_REVIEW.md).

## Delivered

- Semantic light/dark tokens, self-hosted OFL fonts, original SVG poster graphics and icons, English/Arabic RTL, responsive navigation and `/styleguide`.
- Discover with debounced search and cursor pagination; event seating with 500 real controls, zoom, keyboard geometry and a native row/seat picker.
- Owner-scoped checkout with server-clock countdown, idempotent payment retry, clear expiry/conflict recovery and reduced-motion-aware confirmation. Payment is explicitly simulated.
- My Tickets with signed server QR payloads, preparing/ready states, printable ticket layout and authenticated receipt download.
- Organizer paid-gross/currency/tier reporting, daily chart with table alternative, draft creation/publication, queued CSV export and signed-ticket verification. Verification does not record one-time admission.
- Typed auth forms, safe internal return URLs, in-memory access tokens, HttpOnly refresh cookies, single-flight refresh and one retry per failed authorized request.

## Verification and its scope

Local Angular lint, 16 unit checks and production build passed. The browser suite has 68 passing local checks: 56 product-screen combinations (7 screens × desktop/mobile × English/Arabic × light/dark), two styleguide checks, eight interaction/error flows and two print checks. Screen checks run axe WCAG 2 A/AA and 2.1 AA rules, reject horizontal page overflow and catch browser/Angular runtime errors. This is automated evidence, not a claim of complete WCAG conformance or a manual screen-reader audit.

`web/e2e/fixtures.ts` supplies explicit browser-test data only. The two-context fixture race verifies the UI's winner/loser handling and payment path; it does **not** measure SQL concurrency. SQL ownership, report translation, signed-ticket tampering and authorization passed separately in [real-infrastructure run 41278774815](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41278774815). Earlier infrastructure/race experiments retain their original scope in evidence 003.

The separate `browser-sql` job passed in [run 41280172593](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41280172593), commit `fbaf327`. It starts .NET 10 Kestrel with real SQL Server/Redis, registers two accounts through the UI, gates and releases their real hold requests together, pays the winner and checks account isolation. Direct SQL assertions find exactly one paid order and one sold A01. There are no mocked API responses. This focused harness has no worker, so the UI correctly remains in the preparing-ticket state; it does not claim a worker/proxy/QR end-to-end check.

The first Linux frontend CI run found a QR import interoperability issue that the warm local Vite server hid. Dynamic CommonJS imports now normalize `default` versus namespace exports. Ten QR/screen/print checks passed again with `CI=true`, prebundling disabled and a fresh local server. The print checks also caught and fixed dark-theme variables overriding white-paper styling. Print screenshots verify both languages; no server-generated designed PDF is claimed.

Screenshots are in [the design directory](../design/screenshots). Visual review found and corrected mobile seat-map overflow, duplicate conflict announcements, cramped mobile QR, initial heading focus framing, RTL numeric ratios and squeezed organizer table dates. The table now scrolls inside a named, keyboard-focusable region with a mobile hint.

## Dependencies and limits

The QR encoder is lazy-loaded; `qrcode` and `dijkstrajs` are explicit CommonJS build exceptions. No third-party font CDN or stock image requests are needed. A targeted `minimatch` 11.0.1 override fixes GHSA-g3hv-75wg-m249 in the three modern lint dependency paths; lint and build pass, and npm audit reports zero vulnerabilities at verification time. Audit results are time-dependent.

Production data always comes from the API. The worker's downloadable PDF is still a minimal payment receipt; the designed QR ticket uses browser print/Save PDF. A fully designed server-generated PDF, proxy/Compose deployment, generated API client, Lighthouse/seat-map profiling and the remaining benchmark/mutation/load tools are tracked in PROGRESS.md. No production-capacity claim is made.
