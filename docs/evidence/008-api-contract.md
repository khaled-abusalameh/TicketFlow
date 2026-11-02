# API reference and contract evolution — 2026-11-02

Implemented [API integration guide](../API.md), the [v1 OpenAPI snapshot](../api/openapi.v1.json), Development-only Scalar with JWT entry, and generated Angular HttpClient functions/models used by the application. All 22 HTTP operations have stable operation IDs, summaries, descriptions, typed responses, examples and appropriate authorization/header metadata. Binary downloads are modeled as Blob responses. SignalR is documented separately because it is outside the HTTP OpenAPI contract.

![Scalar reference with empty Bearer field](api-scalar.png)

## Verification

Code **91097e5** passed:

- [Verify 41401962692](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41401962692): **96 backend checks** (39 unit, 2 architecture, 55 integration), one additional real-SQL browser race, **18 Angular unit checks**, **68 browser UI checks**, lint, production build, format, PDF checks and npm audit. Backend tests regenerate the full OpenAPI document and reject differences from the committed file.
- [API contract 41401962635](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41401962635): generated-client drift check and semantic comparison with the pre-push contract. Real oasdiff mutation tests rejected operation removal (`api-removed-without-deprecation`), a newly required header (`new-required-request-parameter`) and response type changes (`response-property-type-changed`). The identical-contract control passed. The new-branch zero-before-SHA fallback to the default-branch merge base was also exercised locally.
- [Compose 41401962786](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41401962786): the actual two-API proxy/worker booking journey, generated authentication/booking calls, ready ticket, signed PDF/decoded QR, organizer CSV and infrastructure checks.

Four new .NET documentation cases verify the complete configured contract, JWT metadata, idempotency/rate-limit/Location/ETag headers, PDF binary type, and absence of Scalar/OpenAPI on a fully configured Production host. Two new Angular cases verify generated booking requests retain idempotency/credentials/correlation and the SSR origin does not duplicate `/api/v1`. Existing single-flight refresh/session checks remain passing.

## Native verification

The API was rebuilt and restarted on E:. Scalar loaded with no JavaScript errors and all observed resource requests stayed on the API origin. Its visible Bearer field was tested using a new demo account: **Test Request → GET /api/v1/tickets** sent the exact access token as the Authorization header and returned **200**. The token was never printed or stored in an artifact; the screenshot was captured before authentication.

The full native worker browser journey separately passed after generated-client integration (18.5 seconds of test assertions): actual login, hold/payment, second-browser Sold update, ready QR/notification, PDF download, organizer validation and CSV. This is functional evidence, not a performance benchmark. New account/event fixtures remain in the local demo database as documented in the runbook.

A final documentation-only currency clarification states the actual domain limits: 0–1,000,000, JOD with 3 fractional digits, USD/EUR with 2. The contract was regenerated and its four targeted documentation tests and nonbreaking comparison rerun locally. No runtime booking logic changed.

All source, generated files, caches, new tools, screenshots and local evidence are under `E:\TicketFlow`; private credentials and real QR artifacts remain outside Git. The semantic CLI was checksum-verified before use. Production documentation remains disabled. Explicit URL versioning supports v1 only; no v2 rollout, production payment integration or broader final review is claimed.
