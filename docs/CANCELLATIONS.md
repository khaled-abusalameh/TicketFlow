# إلغاء الحجوزات والاسترجاع / Cancellations and refunds

## الاستخدام

افتح **حجوزاتي** من القائمة، أو **إدارة الحجوزات والاسترجاع** في صفحة التذاكر. اختر الحجز، اكتب سببًا من ٥ إلى ٣٠٠ حرف، ثم راجع المقاعد والمبلغ وأكّد الإلغاء. يمكن اختيار الحجز كاملًا أو مقعد مدفوع واحد. راجع [الإلغاء الجزئي](PARTIAL_CANCELLATIONS.md)؛ لا توجد إعادة تفعيل للحجز أو المقعد الملغي.

**الدفع والاسترجاع تجريبيان فقط. لا توجد بوابة دفع حقيقية ولا تحويل أموال.** الحجز غير المدفوع يُلغى بلا استرجاع. الحجز المدفوع يسترد المبلغ كاملًا تجريبيًا، دون رسوم، وتبقى المقاعد محجوزة حتى تأكيد الاسترجاع. خلال المعالجة يتوقف الـQR فورًا. بعد التأكيد تتحرر المقاعد ويمكن حجزها بحجز جديد، بينما يظل الـQR وملف PDF القديمان غير صالحين للدخول. الملف المحمّل سابقًا لا يُحذف من جهاز صاحبه، لكن التحقق عبر الخادم يرفضه.

عند ظهور «بانتظار الاسترجاع»، لا تُنشئ حجزًا بديلًا على افتراض أن المبلغ تأكّد: الصفحة تُحدّث الحالة تلقائيًا، وخدمة العامل تعيد المحاولة. في حال انقطاع الرد، أعد نفس الطلب أو حدّث حالة الحجز؛ قبول الطلب لا يعني بالضرورة انتهاء الاسترجاع.

## الصلاحيات

| الحساب | إلغاء حجوزاته الشخصية | إلغاء حجوزات الآخرين |
| --- | --- | --- |
| العميل أو أي حساب كمشترٍ | قبل بدء الفعالية، بشرط عدم تسجيل الدخول | لا |
| موظف فحص التذاكر | بنفس شروط العميل | لا؛ صلاحية الفحص لا تمنحه صلاحية مالية |
| مدير النظام | قبل/بعد بدء الفعالية | جميع الحجوزات غير المستخدمة |
| مدير المسرح | صلاحية العميل، أو ضمن نطاق إدارته | موافقة VenueManager الحالية + عضوية Manager في المسرح النشط |
| منظّم الفعالية | صلاحية العميل، أو ضمن نطاق تنظيمه | حساب Organizer حالي + ملكية الفعالية + عضوية Organizer في المسرح النشط؛ الفعاليات القديمة غير المرتبطة بقاعة تتطلب ملكيتها |

**بعد تسجيل دخول مقعد يُمنع إلغاء ذلك المقعد والحجز الكامل للجميع، حتى مدير النظام. تبقى المقاعد الأخرى غير المستخدمة قابلة للإلغاء المنفرد.** يستطيع المخوّل إلغاء حجز غير مستخدم بعد بدء الفعالية بسبب عدم الحضور مثلًا، مع السبب المسجّل. البحث برقم الحجز لا يكشف بيانات خارج صلاحيات الحساب. تغيير الصلاحيات يُراجع من قاعدة البيانات في كل عملية، ولا تكفي صلاحية قديمة داخل JWT.

## API and state machine

- `GET /api/v1/bookings`: latest 100 owned bookings, including cancelled and expired orders.
- `GET /api/v1/bookings/{orderId}`: owned/scoped booking, immutable seat prices, current eligibility and cancellation receipt. Unassigned identifiers return 404.
- `POST /api/v1/bookings/{orderId}/cancel`: `{ "reason": "Group plans changed" }`, Bearer authentication and a nonzero UUID `Idempotency-Key`. Returns 200 with either final cancellation or `RefundPending`; callers must inspect the body, not interpret 200 alone as refund confirmation.

```mermaid
stateDiagram-v2
    Pending --> Cancelled: cancel unpaid group; release owned holds
    Paid --> RefundPending: authorize and check no admission
    RefundPending --> RefundPending: provider timeout/failure; durable retry
    RefundPending --> Cancelled: refund acknowledged; release owned sales
```

Persisted enum values 0–3 are preserved; `RefundPending` is appended as 4. A paid order must enter this state before `ConfirmRefund`. Admission and PDF/QR endpoints accept only Paid orders. Admission cannot be undone. Individual paid-seat refunds use a separate ledger without changing the original order charge; see [partial cancellation](PARTIAL_CANCELLATIONS.md). Offline refund and re-entry remain unavailable.

The order is the cancellation business key. `Cancellations.OrderId` is unique; actor/request-key uniqueness detects cross-order key reuse. Repeating the accepted request returns existing state. A changed reason under the original actor/key returns 409. A newly authorized operator can read/replay the original cancellation but cannot overwrite its initiator, reason or refund. Client prices and refund amounts are never trusted.

## Atomicity, retries and inventory

Cancellation takes the shared management application lock, the actor/key lock, all group seat locks in sorted ID order, then the order update lock. Management writes use the exclusive management lock. Admission uses the same order lock and checks Paid status. Consequently either admission commits or cancellation enters RefundPending; both cannot succeed for the same order. Payment/expiry share the seat-first ordering. Every seat, hold, cancellation/order state and seat-change outbox message commits in one SQL transaction.

The external simulator call is outside the SQL transaction. A durable 60-second claim and a 10-second call deadline prevent concurrent normal processing; retries back off from 5 seconds to 300 seconds. After a process crash or a lost acknowledgement, the same OrderId is the provider idempotency identity. SQL finalization is replay-safe and records one `sim-refund-{OrderId}` reference. Sold seats are released only if still fenced to the original order. Pending cancellation only releases its own hold fence. Delayed/repeated cancellation must never erase a successor's hold or sale.

Redis lease cleanup compares the original hold token, is retried durably, and never deletes a new owner's lease. SQL remains authoritative. During a Redis outage SQL release can be complete while Redis strategies remain temporarily unavailable; recovery cleans the old token (or its original TTL expires). Realtime outbox invalidation and polling refresh inventory; the browser accepts a higher SQL rowversion that changes Sold back to Available, while rejecting stale snapshots.

`RefundRecoveryWorker` is independent of RabbitMQ delivery. The API attempts immediate processing, and the worker scans due records every five seconds in batches of 20. The simulator has no real-money effects. Replacing it with a real provider requires a durable provider adapter, real refund receipt/status reconciliation, and durable compensation for a charge racing unpaid cancellation; the existing charge-compensation simulator is not a production payment integration.

## Read models and reporting

Tickets and downloads recheck live order state. A late OrderPaid delivery can retain the immutable historical ticket/revenue projection but cannot make a cancelled order usable. Customer notifications suppress old confirmation messages for cancelled bookings and show the current cancellation outcome. Cancellation and admission ledgers are retained.

The organizer dashboard includes Paid and RefundPending sales until the refund is confirmed, then excludes the cancelled order. Existing weekly `GrossRevenue`/`RunningGross` CSV exports remain **historical gross settled sales**, not a net-refund statement; use the cancellation ledger for refund reconciliation. Already generated reports are immutable snapshots. No real-money accounting report is claimed.

## Operating and recovery

1. Deploy migration `20261105084155_BookingCancellations` before the updated API and worker. Back up the database first; native backup and all project artifacts stay on E:.
2. Keep the worker running even when API traffic is quiet. Check `Cancellations` where `CompletedAt IS NULL`; `Attempts` and `RetryAt` identify retries. A completed refund with `LeaseCleanupAt IS NULL` needs only cache-token cleanup.
3. If pending processing persists, inspect SQL/Redis availability and the worker warning by OrderId. Do not manually set an order Cancelled, clear sold seats, delete admission rows, or generate another refund identity.
4. Restore SQL only with traffic/admission/refund processing quiesced. Reconcile admissions, cancellations and any provider effects after the backup point before reopening. Never reset a ledger to make a ticket usable again.

```sql
-- Read-only pending/refund-cleanup queue; do not expose customer reasons or identities in logs.
SELECT OrderId, RefundAmount, Currency, RequestedAt, CompletedAt, Attempts, RetryAt, LeaseCleanupAt
FROM dbo.Cancellations
WHERE CompletedAt IS NULL OR LeaseCleanupAt IS NULL
ORDER BY RetryAt, OrderId;
```

Tests cover all three reservation strategies, lost refund acknowledgements/process recovery, duplicate keys, owner/scoped-role revocation, admission/payment races, old projections, bilingual confirmation/accessibility, and a real SQL/browser cancellation → seat reuse → admission scenario. See the milestone evidence for actual run results.

Independent seat admission checks both ledgers. Entry by even one group member blocks cancellation of the entire order, including administrator requests. Unused paid seats can now be cancelled/refunded individually under [the seat cancellation policy](PARTIAL_CANCELLATIONS.md).
