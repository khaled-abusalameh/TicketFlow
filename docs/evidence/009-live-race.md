# Two-buyer race through ticket delivery — 2026-11-03

![Two actual browser sessions competing for A01](seat-race.gif)

The GIF contains four genuine browser checkpoints from the native Windows deployment on E:. It is a 10.8-second presentation loop, **not continuous video or a latency measurement**. The signed admission QR is masked before screenshots are saved. The seat map contains 500 real seats; its viewport scrolls. No responses or UI states are mocked. Payment uses the application's explicitly simulated provider.

## Assertions

`web/e2e/race.spec.ts` creates an event and two independent buyer sessions. Both select A01 before a request barrier releases their real hold requests together. Exactly one response is **201**, the other **409**. The winner pays; the other browser receives the real SignalR `Sold` event. The worker creates the winner's Ready ticket. The loser's ticket list remains empty, and requests for the winner's order and PDF both return **404**. The organizer validates the winning signed QR.

The generated SQL assertions independently require exactly one event order, the correct paid customer, exactly one sold seat linked to that order, and one owner-scoped row in the worker's `Tickets` projection. The actual downloaded PDF is rendered and checked for one page, embedded fonts, Arabic/English text, A01, 35.000 JOD and a QR decoding to the original signed payload.

The corrected native race passed in **8.6 seconds of test execution**, and the separate worker/report journey passed in **12.9 seconds**; direct SQL printed:

```text
PASS: one order, one paid winner, one sold A01, one owner-scoped worker ticket
```

## Proxy deployment coverage

The Compose workflow runs both the existing worker journey and this race. It chooses affinity cookies that reach **different API containers**, then checks the actual hold responses' upstream headers against those choices. The race crosses Nginx, two APIs, SQL Server, Redis, RabbitMQ and the worker. SQL assertions, both downloaded PDFs and GIF generation are separate required CI steps. Native execution uses one API; the native GIF does not claim to show containers.

Code **43ac7be** passed all final gates:

- [Compose 41584923715](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41584923715): the race passed in 15.5 seconds, with HTTP `[409,201]` and distinct actual backends `172.30.87.6:8080` / `172.30.87.8:8080`. Both live journeys, SQL winner assertions, both actual PDF/QR checks, GIF generation, repeatable migrations/seed, telemetry and non-root application checks passed.
- [Verify 41584923632](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41584923632): **96 backend checks** (39 unit, 2 architecture, 55 integration), one additional real-SQL browser race, **19 Angular unit checks**, **68 browser UI checks**, lint, build, format, PDF checks and npm audit passed.
- [API contract 41584923702](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41584923702): generated-client drift and semantic compatibility checks passed.

The extended deployment check exposed a genuine delivery-order bug: the tickets page stopped polling once the PDF projection was Ready, even if the independently consumed notification had not arrived. The page now waits for both projections, with a regression test that deliberately returns the notification later and verifies polling stops afterward. Browser setup also avoids reading a registration response after a full page navigation. The scenarios run separately with a 60-second gap because their shared proxy IP is subject to the unchanged 10-per-minute authentication limit.

## Reproduce on the native E: environment

Start the native services and frontend using the local runbook, then:

```powershell
. E:\TicketFlow\work\env.ps1
$env:PLAYWRIGHT_BROWSERS_PATH='E:\TicketFlow\tooling\playwright'
$env:TICKETFLOW_BASE_URL='http://127.0.0.1:4207'
$env:TICKETFLOW_FULL_STACK='1'
Set-Location E:\TicketFlow\repo\web
npx playwright test e2e/race.spec.ts --reporter=list
Set-Location E:\TicketFlow\repo
$proof=Get-ChildItem web/test-results -Filter race-proof.json -Recurse | Select-Object -First 1
sqlcmd -S '.\SQL2022' -E -C -d TicketFlow_Local -b -i (Join-Path $proof.DirectoryName 'assert-race.sql')
python scripts/render-race-gif.py $proof.FullName E:\TicketFlow\work\race-review\seat-race.gif
Remove-Item Env:TICKETFLOW_BASE_URL,Env:TICKETFLOW_FULL_STACK
```

Use Python with the pinned Pillow dependency in `scripts/requirements-pdf.txt`. Browser screenshots, generated SQL, manifest and ticket verification files go into the ignored `web/test-results` directory, which Playwright replaces on the next run. Preserve evidence elsewhere on E: before rerunning. Do not publish the raw ticket PDF/JSON or failure traces: these can contain admission or authentication credentials. Only the masked GIF is checked in. The renderer also writes a review sheet for inspecting all four frames.

For Compose, use the [container runbook](../COMPOSE.md); the workflow demonstrates the SQL command and actual PDF verification. Local Windows containers remain blocked by firmware virtualization and the absent engine. This two-buyer correctness case does not measure deployment capacity, throughput, reconnect behavior or failure recovery; the earlier dedicated tests cover other scenarios separately.
