# Bilingual ticket PDF

The **Download ticket PDF / طھظ†ط²ظٹظ„ ط§ظ„طھط°ظƒط±ط© PDF** action downloads an admission ticket containing both English and Arabic. It uses the approved paper/green/ink identity, Barlow Condensed and IBM Plex Sans Arabic, the actual event/venue, date, seat, tier, amount and booking reference. Arabic shaping and RTL are handled by Chromium; fonts are embedded so recipients do not need to install them. Text remains selectable. Tagged output is enabled, but PDF/UA compliance is not claimed.

The usual format is one A5 page. Long titles use a compact layout; pathological maximum-length labels fall back to one A4 page rather than clipping or shrinking everything. Times are explicitly UTC because the current event model has no venue timezone. Event titles and venue names remain the organizer's original text; labels and explanatory text are bilingual. Demo payments are clearly marked.

## Delivery and authorization

`GET /api/v1/tickets/{orderId}/download` requires the authenticated owner, a paid order and the worker's ready projection. Missing/not-ready/other-owner tickets return 404. Existing ready orders automatically get the new layout; there is no data migration. The internal worker receipt remains a readiness projection, but is no longer the user-facing download.

The API builds the PDF on demand with exactly the signed payload exposed by the tickets API. It does not send signing keys through broker messages. Responses are private/no-store and use the existing booking rate limit. Each API has one lazy browser and at most two isolated rendering contexts; queue contention and browser failures return retryable 503 responses. The template HTML-encodes event data, uses only embedded local fonts/images, disables JavaScript and service workers, and aborts network requests. No third-party PDF service is used.

## Browser runtime

After building Release, install the matching browser once (repeat after a Playwright package upgrade):

```powershell
# This workstation: keep downloads and temporary files on E:.
. E:\TicketFlow\work\env.ps1
$env:PLAYWRIGHT_BROWSERS_PATH='E:\TicketFlow\tooling\playwright'
pwsh src/TicketFlow.Api/bin/Release/net10.0/playwright.ps1 install chromium --only-shell
```

`scripts/local-env.ps1` supplies the E: browser location to the native API. On Linux, use `install --with-deps chromium --only-shell` to install required OS libraries too. The API Docker image already installs its matching headless Chromium under `/ms-playwright` during the build and runs the application as the non-root app user. The worker image does not need Chromium. Preserve the bundled third-party notices and the font notices copied to `/app/licenses`.

`scripts/verify.ps1` installs the browser before running the PDF checks. Unless explicitly overridden, its browser cache is the sibling `tooling/playwright` directory (`E:\TicketFlow\tooling\playwright` on this workstation). A fresh Linux host also needs the OS dependencies above. This browser requirement applies even to `-SkipContainers` because the PDF renderer tests use real Chromium without Docker.

## Verification

`TicketPdfTests` checks HTML escaping and produces ordinary, long bilingual and maximum-length unbroken-label fixtures. `ExperienceTests` verifies readiness, ownership, PDF MIME/header and no-store. Set `PDF_OUTPUT_DIR` to retain the fixture PDFs and expected data. The full worker browser test separately saves the actual API download and its expected QR under ignored `web/test-results`.

Install Python requirements and Poppler, then run:

```sh
python -m pip install -r scripts/requirements-pdf.txt
python scripts/verify-ticket-pdfs.py path/to/pdf-output
```

The checker rasterizes each PDF with `pdftoppm`, requires one page per seat, embedded fonts, selectable Arabic/English text, the expected seat/amount, and decodes the QR from the rendered image. The complete decoded payload must match the tickets API payload. `--pdftoppm` accepts an explicit executable path. CI runs this for both template fixtures and the actual Compose download. Local dependencies and rendered review files are under `E:\TicketFlow\tooling` and `E:\TicketFlow\work\pdf-review`.

The checked-in [preview](../output/pdf/ticketflow-bilingual-demo.pdf) contains synthetic fixture data and an intentionally invalid admission signature. It demonstrates the layout and scannable QR, and cannot admit anyone. Real downloaded tickets and their QR values are private artifacts and must not be committed.

## Group tickets

Each seat has an independent signed QR and bilingual PDF, including its own price and the shared booking reference. `GET /api/v1/tickets/{orderId}/seats/{seatId}/download` downloads that seat only. The existing order download returns a bundle with one page per seat. Both routes enforce ownership, Paid state and worker readiness; an unknown seat returns 404.

The verifier checks every page, embedded fonts, Arabic/English text, seat/amount, and unique decoded QR payloads. Fixtures include a ten-page group and a two-page maximum-length group. See [independent ticket compatibility and deployment](INDEPENDENT_TICKETS.md).

After a seat cancellation request, that seat is removed from ticket listing and PDF downloads immediately. The combined booking PDF contains remaining eligible seats only, preserving their original QR payloads. Previously downloaded cancelled QR codes are rejected at the online gate.
