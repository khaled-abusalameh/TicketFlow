# Native local worker workflow — 2026-11-01

Scope: priority 1, real local services on Windows. SQL Server 2022, RabbitMQ 4.4.0 / Erlang OTP 29.1.2, isolated Windows Redis 3.0.504, release API/worker and Angular development server. All project binaries, data, caches and logs are under `E:\TicketFlow`. [Repeatable commands and limitations](../LOCAL_WINDOWS.md).

`TICKETFLOW_FULL_STACK=1 npx playwright test e2e/worker.spec.ts --reporter=list`: **1 passed, 10.6 seconds total**. The 9.1-second browser scenario used real HTTP and two independently authenticated browser contexts.

| Check | Observed |
| --- | --- |
| Organizer creates and publishes an event | HTTP 201, then published |
| Buyer holds A01 and confirms simulated payment | Paid confirmation displayed |
| Separate organizer browser receives a Sold update | Actual `SeatChanged` WebSocket frame; A01 disabled |
| Worker ticket projection | Ready badge and signed QR image displayed |
| Notification projection | Exactly one in-app notification for the same order |
| Receipt download | Actual downloaded bytes begin `%PDF-` |
| Organizer validates signed QR | Valid paid ticket displayed |
| Queued revenue export | Ready, downloaded CSV header plus exactly one data row; 35.000 JOD |
| SQL projection consistency | Exactly one row each in Tickets, Notifications and RevenueFacts for the verified order |
| RabbitMQ topology | Four active consumer queues, one consumer each; all main/retry/dead queues drained |
| Launcher lifecycle | Re-initialization preserves keys/config; duplicate starts ignored; worker stop/restart succeeds |

Verified event: `27508e9b-a50a-437f-8513-91ca6d753cd2`. Verified order: `684e2512-9f3a-4e26-810f-f3f3897d01a0`. IDs identify isolated demo fixtures, not customer data. Tokens, cookies, signing material and QR contents are excluded from this evidence.

Two initial test-harness failures were corrected: reading an authentication response after browser navigation, and assuming two rather than three fractional digits in SQL's JOD output. The application workflow itself reached Ready and generated the report before the second assertion was corrected. The successful run above includes every assertion.

This verifies one API, one worker and direct development-proxy SignalR. It does not verify the planned two-API reverse proxy deployment, modern local Redis, load capacity, browser-print appearance or polished bilingual server PDFs. Redis 3 is archived and restricted to this loopback development check. PDF bytes were checked, not visually reviewed. Payment is simulated and notifications remain inside the app. The existing container-backed resilience/race tests remain separate evidence.

Published code: `e5baa1a`. All three jobs (backend, frontend, browser-sql) passed in [GitHub run 41283236330](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41283236330). Local Angular lint, TypeScript checking and PowerShell parsing also passed. After the worker restart, all four main queues again had one consumer and zero queued messages. SQL had zero unpublished outbox messages; each of the three projection consumers had exactly one inbox receipt for the verified paid event.
