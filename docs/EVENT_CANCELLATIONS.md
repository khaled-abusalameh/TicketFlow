# إلغاء الفعالية كاملة / Event cancellation

## الاستخدام والصلاحيات

من **المسارح** أو **شباك التذاكر** افتح **إلغاء فعالية / متابعة الاسترجاع**، أو `/event-cancellations`. اختر الفعالية، راجع الحجوزات والمبالغ حسب العملة، ثم **مراجعة الإلغاء**. أدخل سبباً من ٥ إلى ٣٠٠ حرف وأكّد. لا يمكن التراجع عن الإلغاء.

- مدير النظام، مدير المسرح المخوّل أو منظّم الفعالية المعيّن يستطيع الإلغاء ضمن صلاحياته الحالية. موظف فحص التذاكر والعميل لا يستطيعان ذلك.
- تُقبل الفعالية المنشورة قبل موعدها فقط، بشرط عدم تسجيل دخول أي تذكرة، حتى إن حصل الدخول مبكراً. يُعاد التحقق عند التأكيد.
- يتوقف البيع والدفع الجديد والدخول فور قبول الإلغاء. لا تعود التذاكر القديمة صالحة، ولا يُتاح تنزيل PDF جديد لها.
- تُلغى الحجوزات غير المدفوعة دون استرجاع. تُسترجع فقط القيم المدفوعة المتبقية، وتُحفظ الاسترجاعات السابقة والمعلّقة بنفس هوياتها.
- تعرض الشاشة التقدم والحجوزات المتعثرة، وتتحدث كل ١٠ ثوانٍ أثناء المعالجة. لا ترسل طلبات استرجاع بديلة؛ تعيد الخدمة المحاولة تلقائياً.
- الدفع والاسترجاع في هذا المشروع **تجريبيان**؛ لا تتحرك أموال حقيقية.

## Acceptance boundary and recovery

`POST /api/v1/event-cancellations/{eventId}` requires Bearer authentication, a non-zero UUID `Idempotency-Key`, and `{ "reason": "..." }`. It returns **202** with the monitor and `Location`. Reuse the same key/reason after an ambiguous response. A key cannot be reused for a different event/reason. EventId is also the unique business identity, so a second authorized request never starts another event job.

Acceptance holds the shared management lock and exclusive event lifecycle lock. Hold creation, payment initiation/completion, admission and individual cancellation use the shared event lifecycle lock before their inventory/order locks. Acceptance commits `Event.Status=Cancelled`, one `EventCancellations` record and a durable `EventCancellationItems` snapshot of all existing orders in the same SQL transaction. No provider call occurs in this transaction. Admission in either legacy `Admissions` or `SeatAdmissions` blocks acceptance. Revoking the initiating actor later prevents their further management access but does not abandon work already authorized and accepted.

The existing five-second refund recovery worker prepares at most 20 due event items per batch, then processes existing whole and seat refund queues. Preparation locks sorted inventory, then the order:

| Existing booking | Preparation |
| --- | --- |
| Whole cancellation pending/completed | Reuse it; do not create seat refunds |
| Paid with zero or more seat cancellations | Preserve all prior seat refund IDs; create only missing seat refund intents at immutable line prices |
| Pending/unpaid | Cancel and release owned holds; persist a zero-value completed cancellation with lease cleanup pending |
| Expired/cancelled without a payment | No new refund |
| RefundPending without its full ledger | Retry with a generic reconciliation error; never manufacture a replacement refund |

Refund acknowledgements and SQL inventory release remain atomic under the existing processors. Provider identity is the original OrderId for a whole refund or persisted SeatCancellation.Id for a partial refund. A lost acknowledgement retries that identity. Redis cleanup uses original hold fencing tokens; an old cleanup cannot release another holder. Old paid projection deliveries cannot reopen admission because authoritative event status is checked. A replay of an already committed payment receipt does not issue compensation alongside remaining-seat refunds; it performs no new sale.

## Monitor contract

- `GET /api/v1/event-cancellations`: latest 200 manageable published/cancelled events, filtered by current database permissions.
- `GET /api/v1/event-cancellations/{eventId}?offset=0`: preview or progress, 100 booking rows per page; totals cover the full event and remain separate per currency. Scope failures return 404.
- `Preview`: no event cancellation accepted. `Processing`: some items/refunds remain. `Completed`: every item prepared and each paid booking's refund acknowledgements complete, including zero-price seats. Unpaid bookings must be closed. Redis cache cleanup may finish later.
- Rows show `Queued`, `RefundPending`, `Retrying` or `Completed`. Retrying identifies preparation errors or repeated pending refund attempts; messages contain no provider exception text. Original payment and already-refunded totals remain visible.

Public event details now read authoritative SQL status instead of the 60-second details cache. Seat snapshots retain their short cache behind a SQL event-status check. Already displayed/client-cached pages may remain visible briefly, but cannot sell or admit after cancellation. The monitor uses `no-store`. Customer booking details display the event cancellation immediately, even before their refund intent is prepared.

## Deployment and operations

Apply additive migration `20261106091847_EventCancellation` after an E: backup and **upgrade every API and worker together**. Old binaries do not enforce the lifecycle boundary; do not run mixed versions or roll back after accepting cancellations. Keep the application services stopped while replacing the native Release binaries. The native backup `E:\TicketFlow\data\TicketFlow-before-event-cancel-20261106.bak` was created with COPY_ONLY/CHECKSUM and passed RESTORE VERIFYONLY; this is not a full restore rehearsal.

For a stuck monitor, check API/worker health, the event/item records, pending `Cancellations`/`SeatCancellations`, Attempts/RetryAt and inventory/admission invariants. Preparation retries after 30 seconds; provider retries use the existing bounded backoff. Correct the operational fault and restart the current worker if necessary. **Do not delete ledgers, reset payment/refund identities, reopen the event or manually mark refunds complete.** The read-only `scripts/audit/event-cancellation-status.sql` reports aggregate queue state without personal reasons or ticket codes.

Retain event jobs/items with all order, admission and refund ledgers. A backup restore must reconcile any effects after the backup before reopening traffic. There is no cancellation undo, postponement, external email delivery, released hall-scheduling slot, or real payment gateway in this milestone. Hall assignments stay for scope/audit. The existing simulated in-flight charge compensation is not a durable real-provider reconciliation mechanism; real money integration requires that separate work before production.

[Implementation evidence](evidence/018-event-cancellations.md) · [Seat refunds](PARTIAL_CANCELLATIONS.md) · [Operations](OPERATIONS.md)
