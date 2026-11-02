# Bilingual ticket PDF — 2026-11-02

The authenticated ticket download now produces the designed Arabic/English admission PDF with embedded fonts and a scannable QR. [Runtime, authorization and verification instructions](../TICKET_PDF.md).

## Native Windows evidence

- Real browser journey against the native API, SQL, RabbitMQ, Redis and worker passed: payment simulation, ready projection, notification, live Sold update, PDF download, organizer QR verification and revenue CSV. No API responses were mocked.
- The actual downloaded PDF was rasterized at 180 dpi. The checker found one page, embedded fonts, selectable Arabic/English text, seat A01 and 35.000 JOD. The complete QR decoded from that image matched the signed payload returned by the tickets API.
- Three renderer fixtures also passed: ordinary bilingual content (A5), long Arabic/English title and venue (A5), and maximum-length unbroken labels (A4). All four rendered documents were inspected visually for Arabic shaping, spacing, clipping and QR placement.
- Source, downloads, output, new dependencies and caches remain under `E:\TicketFlow`. Native builds completed with zero warnings/errors. The PDF review used existing bundled Python/Poppler executables; newly installed Python QR tooling lives on E:.

The local browser test's assertions completed in 14.2 seconds; Windows development-server cleanup needed termination of that test's own Angular process, after which the runner reported one pass. This is functional evidence, not a throughput or latency benchmark.

## Linux verification

Code commit **22a7612** passed [Verify run 41397080399](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41397080399): 92 backend checks (39 unit, 2 architecture, 51 integration), an additional real-browser SQL check, 16 Angular unit checks and 68 fixture browser checks, plus lint/build/format and npm audit. The PDF checker separately verified all three real Chromium-generated fixture PDFs, including full QR decoding.

## Preview and limits

The complete [Compose run 41397080403](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41397080403) also passed on **22a7612**: two APIs behind Nginx, worker delivery, actual PDF download and full rendered-QR verification, repeatable migrations/seed, Redis 8, telemetry and non-root application checks. The API image grants read/execute access to the published Playwright driver and installed browser; it does not switch the API to root.

[Download the safe preview](../../output/pdf/ticketflow-bilingual-demo.pdf). SHA-256: `d2128b72e67c9791c4fdb583f4ecc4cb81f504cfff8f978181ec4893bc04441e`. Its data and admission signature are synthetic; real customer tickets and QR values are not committed.

The PDF is tagged, not certified PDF/UA. Labels are bilingual; organizer-supplied names remain unchanged. Times explicitly use UTC until the domain gains venue timezones. The simulated payment is clearly disclosed. The API renders on demand after the durable worker-ready projection; this change does not migrate old receipt bytes or claim production load capacity. Local Docker remains unavailable because firmware virtualization is disabled; native and Linux-container evidence are kept separate.
