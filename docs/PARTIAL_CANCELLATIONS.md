# إلغاء مقعد واسترجاع قيمته / Individual seat cancellation

## الاستخدام

من **حجوزاتي → إدارة الحجز** اختر المقعد من «شو بدك تلغي؟»، اكتب السبب، ثم راجع رقم المقعد ومبلغ الاسترجاع وأكّد. الإجراء يخص المقعد المعروض فقط. تبقى تذاكر المجموعة الأخرى وأرقام QR كما هي، ويمكن إلغاء مقعد غير مستخدم حتى لو دخل صاحب مقعد آخر.

التذكرة التي دخل صاحبها لا يمكن إلغاؤها، حتى بواسطة مدير النظام. الدخول القديم المسجّل للمجموعة كاملة يمنع إلغاء أي مقعد منها. العميل يلغي قبل بدء الفعالية؛ مدير النظام أو المدير/المنظّم ضمن الصلاحية الحالية يستطيع إلغاء المقعد غير المستخدم بعد البدء. موظف الفحص لا يلغي حجوزات الآخرين.

**الاسترجاع تجريبي فقط، ولا توجد حركة أموال حقيقية.** المبلغ هو السعر الأصلي للمقعد في الحجز، بلا رسوم أو خصم. عند قبول الإلغاء يتوقف QR المقعد وتنزيل PDF الخاص به فورًا. يبقى كرسيه محجوزًا حتى تأكيد الاسترجاع، ثم يتحرر ليحجزه شخص آخر. الصفحة تعرض قيد المعالجة/مؤكد وتتحدث تلقائيًا؛ لا تعتبر قبول الطلب تأكيدًا للاسترجاع.

الحجز غير المدفوع يُلغى كاملًا بالطريقة السابقة. بعد أول إلغاء جزئي، ألغِ المقاعد المتبقية كل واحد لحاله؛ زر إلغاء الحجز الكامل يتوقف لمنع تداخل الاسترجاعات. لا يوجد تراجع عن الإلغاء أو إعادة دخول.

## Contract and state

`POST /api/v1/bookings/{orderId}/seats/{seatId}/cancel` accepts `{ "reason": "One person cannot attend" }` with Bearer authentication and a nonzero UUID `Idempotency-Key`. Reason length is 5–300 characters. Prices and ownership come from SQL; no amount is accepted from the caller. Unknown/unassigned order or seat returns 404; used/closed seats or conflicting intent return 409; expired customer permission returns 403. A successful 200 may still contain RefundPending.

`BookingManagement.seatStatuses` contains per-seat status, authoritative `canCancel`, blocked reason and optional refund receipt. `refundedAmount` and `refundPendingAmount` describe individual seat refunds. The existing `cancellation` field still represents whole-order cancellation. The booking amount and immutable seat lines retain the original purchase; do not subtract refunds twice.

The order remains Paid in persistence as the original charge record while seat cancellation state lives in `SeatCancellations`. If all seats have completed refunds, the management view reports Cancelled. Ticket listing/PDF generation excludes seats immediately upon a cancellation request, and excludes the booking if none remain. The combined PDF contains remaining eligible seats only. Previously downloaded files remain on recipients' devices, but online admission rejects the cancelled codes permanently, including after inventory is resold. Remaining QR payloads do not change.

```mermaid
stateDiagram-v2
    PaidSeat --> RefundPending: authorized request; no admission
    RefundPending --> RefundPending: retry same refund identity
    RefundPending --> Refunded: acknowledgement; release owned chair
    PaidSeat --> Admitted: atomic gate confirmation
```

## Atomicity and recovery

The new ledger has composite `(OrderId, SeatId)` identity, unique stable refund ID and unique actor/request key. It snapshots the original price/currency, provider payment reference, actor, reason, request time, completion/reference and retry/cleanup state. Both full and seat cancellation paths share the actor/key lock and cross-check both ledgers; a key cannot change seat/order/reason or switch to whole cancellation.

Requests take the shared permission lock, actor/key lock, all original seat inventory locks in sorted order, then the order lock. Gate confirmation takes that same order lock and checks the seat cancellation ledger. For the target seat either admission or cancellation wins; another seat can still enter. Full cancellation and individual cancellation cannot both become accepted for the order.

The refund call receives stable refund ID, order, seat, immutable Money and original payment reference through a separate `RefundSeatAsync` operation. It never calls the full-refund method. Unsupported provider implementations fail closed; the current configured simulators support this operation. Claims last 60 seconds, calls have a 10-second deadline and durable retries back off up to 300 seconds. A lost acknowledgement repeats the same provider identity and amount. SQL finalization and its seat-change outbox event commit together. Release is fenced to the original sold order, and Redis cleanup uses the original hold token, so a retry cannot release a successor booking.

The existing worker recovery loop processes both ledgers without requiring RabbitMQ to be available. Monitor `SeatCancellations.CompletedAt`, `Attempts`, `RetryAt` and `LeaseCleanupAt`; never manually release inventory or delete ledgers to bypass a pending refund. The dashboard excludes completed refunded seat amounts/counts, while pending amounts remain until acknowledged. Weekly CSV exports remain explicitly historical gross settled sales, not a net-refund report.

## Coordinated deployment

Close admission/cancellation traffic and stop all old API and refund worker instances. Back up and verify SQL, then apply `20261106075805_SeatCancellations` and `20261106083822_PartialSeatResale` and deploy API, worker and frontend together. Old binaries ignore the new cancellation ledger and are unsafe after partial refunds. Do not use a mixed-version rollout or downgrade after accepted seat cancellations. Retain both admission ledgers and both refund ledgers. After a restore, reconcile post-backup admissions/refund effects before reopening; prefer a forward fix.

Native backup: `E:\TicketFlow\data\TicketFlow-before-seat-cancellation-20261106.bak`, copy-only/compressed/checksummed and RESTORE VERIFYONLY passed. All local source, tooling and evidence remain under E:.

[Verification](evidence/017-partial-seat-cancellations.md) · [Whole cancellation policy](CANCELLATIONS.md) · [Independent tickets](INDEPENDENT_TICKETS.md)

The resale migration changes the legacy unique filtered Orders.SeatId index to a non-unique lookup index. Orders.SeatId is a historical primary line, so multiple paid charge records can legitimately refer to that same seat after a partial refund/resale. Current ownership is enforced by the single Seats.SoldOrderId fence, rowversion and the existing atomic seat-lock/hold/payment transaction for every order line. A primary and a secondary seat resale are tested through payment completion. Do not recreate the old unique index after resale history exists.
