# Independent seat tickets

A group keeps one booking, customer and payment. Every seat gets its own signed QR and bilingual PDF. In **My Tickets / تذاكري**, download each seat and send that file privately to its holder. Members can arrive at different times. The booking download combines one page per seat, so share individual files when holders should receive only their own ticket.

The gate previews and confirms one seat at a time. Only **Admitted** is a new entry; **AlreadyUsed** and **Replay** do not authorize another entry. The original operator/time is retained. The ticket collection refreshes admission status while open. The system requires an online confirmation; it does not support offline entry or re-entry.

## Booking and cancellation

Per-seat ticketing does not create extra orders, payments, charges or revenue projections. Each page shows its seat price and the shared booking reference. Whole-order cancellation and simulated full refunds remain available under existing permission/time rules only before anyone enters. Once any seat enters, cancellation of the whole order is forbidden, including for administrators. [Individual cancellation/refunds](PARTIAL_CANCELLATIONS.md) are available for unused paid seats; other group members entering does not prevent cancellation of an unused seat. Payment/refund processing is still simulated.

## Contract and integrity

- `TicketView.seatTickets` contains each seat ID, immutable label/tier/price, readiness, signed payload and nullable admission time. Group parent QR is null; single-seat parent QR mirrors the seat payload.
- `GET /api/v1/tickets/{orderId}/seats/{seatId}/download` returns one seat PDF; the original order download returns all seat pages. Both require the authenticated booking owner, Paid state and worker readiness. Another owner or unknown seat returns 404; responses are private/no-store.
- TF2 signs order, customer and seat together. It cannot be moved to another seat/order. The QR contains no customer email or name. There is no public ticket sharing endpoint.
- `SeatAdmissions` has composite `(OrderId, SeatId)` identity, an actor/request-key unique index and restrictive order-line/operator foreign keys. Admission holds the order lock, rechecks permissions/payment/readiness/signature and commits once. A simultaneous duplicate loses; an uncertain retry with the same actor/key returns Replay. Reusing that key for another seat conflicts.
- History merges new seat entries with legacy group entries. Both ledgers are checked during admission and cancellation/refund processing. No used-ticket reset/undo endpoint exists.

## Existing tickets

New downloads generate seat-bound TF2 codes for existing paid/ready orders as well as new orders. Existing TF1 single-seat codes still work against the same admission state. An unused old TF1 group code returns **409 ticket.upgrade_required**: the owner must download and distribute the new seat tickets. Never admit the whole group from that old code. An old group already recorded in `Admissions` keeps every seat used; generating new PDFs never reopens it.

## Coordinated deployment and recovery

1. Close admission and stop **all** gate/API instances. Do not leave an old API behind a proxy. Take and verify a database backup; local artifacts belong under `E:\TicketFlow`.
2. Apply `20261105101729_IndependentSeatAdmission` after the existing migrations. It adds the seat ledger without deleting or rewriting the original admission ledger.
3. Deploy the updated API and frontend together, then restart services and verify readiness. Check an unused seat, a used seat and legacy behavior before reopening entry.
4. Never run mixed old/new admission APIs: old servers do not consult `SeatAdmissions`. Do not roll back to an old binary after new seat admissions exist. Prefer a forward fix.
5. Retain both ledgers and their request keys throughout the ticket/recovery horizon. Do not run migration Down or clear admission rows. A restore can lose entries after the backup: close entry and reconcile those admissions before reopening.

The native upgrade used a copy-only compressed/checksummed backup at `E:\TicketFlow\data\TicketFlow-before-seat-tickets-20261105.bak`. Real PDFs, QR values, authentication state and browser traces stay private under E:; committed evidence must contain only sanitized data or synthetic invalid QR signatures.

[Verification](evidence/016-independent-seat-tickets.md) · [Gate setup](TICKET_ADMISSION.md) · [PDF runtime](TICKET_PDF.md) · [Cancellation rules](CANCELLATIONS.md)
