# Group bookings

A customer can toggle **1–10 available seats from the same event and currency**, review individual prices and the aggregate, then reserve the entire selection. A group has one customer, order, ten-minute expiry and simulated payment. Each seat has its own signed ticket/QR and independent admission. Whole-order cancellation and simulated full refunds are supported before any seat enters; individual paid-seat refunds are available through [partial cancellation](PARTIAL_CANCELLATIONS.md). See [independent tickets](INDEPENDENT_TICKETS.md).

## API and compatibility

`POST /api/v1/events/{eventId}/group-holds` requires authentication and a UUID `Idempotency-Key`:

```json
{ "seatIds": ["11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"] }
```

Use actual inventory IDs. Empty, duplicate, missing or more than ten IDs are rejected. Foreign-event or mixed-currency selections cannot create an order. Prices come from the database, not the request. The response is a booking receipt; `seats` lists each seat ID, label, tier, price and currency, and `amount` is the aggregate. An unavailable member rejects the entire request without retaining partial holds.

The existing `/holds` route remains available for single seats. `seatId` and `holdId` remain the primary/first line for older clients; they do **not** describe every seat in a group. New clients must use `seats`. The additive property is optional in the OpenAPI schema for downlevel response compatibility, but this server populates it. Details, tickets, signed-QR validation and PDF downloads resolve every order line.

A retry with the same customer, key and same set of seats, in any order, returns the same order. Reusing that key for another set returns a conflict. Group fingerprints hash the sorted identifiers; single-seat fingerprints retain their original format. Payment retries use the existing payment endpoint and UUID key. One payment charges the aggregate and sells all order lines in one transaction. Retries after success do not create a second payment, ticket or notification.

## Persistence and concurrency

`OrderSeats` snapshots each held seat's label, tier and immutable price. `Orders.SeatCount` supports seat-based dashboard counts; revenue remains the total per order. The legacy primary seat/hold columns are retained. The `GroupBookings` migration backfills one order line for every existing order, using its original order amount/currency, so existing bookings remain readable.

Hold, payment and expiry acquire inventory locks in sorted identifier order. SQL commits all inventory, holds, order lines, idempotency and outbox changes together. Pessimistic, optimistic and Redis-lease reservation modes share the group invariant; failed lease attempts release only owned tokens, with TTL as fallback. Expiry processes the whole pending order and checks each current hold fence, so it cannot release a later customer's re-held seat.

One `OrderPaidV1` drives one ticket, notification and revenue projection. Its legacy seat field remains the primary line; user-facing ticket rendering reads `OrderSeats`. Seat-change messages are emitted for each affected seat. Projection inbox/business keys prevent duplicate group revenue.

## UI and tickets

The map supports mouse, keyboard and list selection, toggle removal and a visible maximum. The selected list shows each price and the total. Selection alone does not reserve inventory. If a selected seat becomes unavailable, submission is blocked until the customer removes it; the app never silently books a smaller group. Sign-in return URLs preserve all selected IDs.

Checkout explains the shared payment and independent seat QRs. My Tickets shows one card per seat with its own price and entry status. Download one bilingual PDF per seat, or the booking bundle with one page per seat. Normal pages use A5; exceptionally long labels use A4. Tests cover ten distinct seat QR pages and maximum-length labels.

## Deployment and verification

Stop all gate/API instances, back up the database, then apply migrations and deploy the updated API/worker/frontend together; follow the coordinated procedure in INDEPENDENT_TICKETS.md. A migration rollback after creating group orders would discard order lines: prefer a forward fix or a verified coordinated restore. Do not run an old application against new group orders.

- `GroupBookingTests`: overlapping group races in all three modes, no partial holds, reorder/idempotency, aggregate payment, duplicate delivery, expiry/re-held safety, cross-owner denial and invalid event/currency selections.
- `web/e2e/groups.spec.ts`: English/Arabic desktop/mobile selection, keyboard toggles, checkout, legacy-response rendering, axe, overflow and ten-seat limit.
- `web/e2e/groups-live.spec.ts`: real overlapping groups, one 201 and one 409, retry, ownership, payment, worker, notification, QR validation and downloaded PDF. Opt in with `TICKETFLOW_FULL_STACK=1`; Compose runs it with real services and directly checks SQL inventory/order/hold counts.
- `TicketPdfTests` plus `scripts/verify-ticket-pdfs.py`: one page per seat, embedded fonts, Arabic/English text, each seat price and unique decoded QR; legacy template fixtures also remain covered.

Admission and cancellation are described in [gate operations](TICKET_ADMISSION.md) and [cancellation policy](CANCELLATIONS.md). Earlier milestone evidence remains historical; current acceptance is recorded in [evidence 016](evidence/016-independent-seat-tickets.md).
