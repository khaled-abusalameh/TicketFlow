# Ticket inspectors and one-time admission

## إعداد حساب الموظف

1. الموظف يسجّل حسابًا عاديًا ببريده وكلمة مروره؛ لا ترسل كلمة المرور لمدير النظام.
2. مدير النظام يفتح **المسارح → الحسابات والصلاحيات**، يبحث بالبريد ويختار **موظف فحص التذاكر / Ticket inspector** ثم **تطبيق الصلاحية**.
3. مدير النظام أو مدير المسرح يختار المسرح، ثم يضيف البريد ضمن **صلاحية المسرح: موظف فحص التذاكر**. اعتماد الحساب وحده لا يمنح الوصول لأي مسرح.
4. الموظف يسجّل الدخول مجددًا بعد الاعتماد، ويفتح **فحص الدخول / Ticket gate** (`/gate`). يختار الفعالية الصحيحة قبل المسح.
5. يستخدم الكاميرا، أو صورة QR، أو يلصق الرمز من قارئ خارجي. تظهر تفاصيل الفعالية والمقاعد؛ المعاينة وحدها لا تسمح بالدخول.
6. عند حضور كامل المجموعة يضغط **تأكيد دخول المجموعة**. **تم تسجيل الدخول** هو نجاح العملية. **مستخدمة سابقًا — الدخول مرفوض** يعني عدم السماح بالدخول. يظهر وقت الدخول الأول واسم الموظف الذي سجّله.
7. إذا انقطع الاتصال لا تسمح بالدخول حتى تتأكد النتيجة. أعد نفس محاولة التأكيد. نتيجة **الطلب مسجّل سابقًا** تعني نجاح الطلب السابق، وليست إذنًا بإدخال المجموعة مرة أخرى.

لإيقاف الموظف، احذف تعيينه من المسرح أو غيّر صلاحية حسابه إلى Customer. السيرفر يراجع الصلاحيات الحالية عند كل تأكيد؛ الجلسة القديمة لا تتجاوز سحب الصلاحية.

## Scope

An Inspector has access only to published events attached to halls in explicitly assigned active venues. This grants no global user administration, venue editing, event creation, organizer dashboard or revenue reporting. Administrators can operate the gate for all published events, including legacy events without hall allocation. Legacy events are not silently assigned to an inspector's venue. An administrator can inspect them explicitly.

A ticket represents one order, including all seats in a group. One confirmation admits the entire group once; partial arrivals, split tickets, re-entry, undo, cancellation and refunds are separate features. Operators choose the correct event/date manually; no automatic door-opening time window is imposed. Event choices are capped at 200 and history at the latest 100 entries. Online SQL confirmation is mandatory; offline admission is deliberately unavailable.

## Camera and privacy

The camera starts only on an explicit button press and stops on detection, stop, event change, manual edit or navigation. Denial/unavailable camera offers image and pasted-code alternatives. Camera use requires the browser's permission and HTTPS, except localhost. Remote phones cannot use a plain-HTTP LAN address for camera access; configure HTTPS for a venue deployment. USB keyboard scanners can enter the signed payload into the code field, followed by Inspect.

PNG/JPEG/WebP images up to 10 MB are decoded on the device with pinned `jsqr` 1.4.0 (Apache-2.0). The decoder is loaded on demand. Frames/images are not uploaded or stored; only the decoded signed code goes in the authenticated POST body. Never put QR payloads in URLs, screenshots, logs, analytics, support tickets or committed evidence. Testing covers synthetic video frames, image decoding and denied permission; it does not certify every physical camera or low-light environment.

## API

All routes require authentication and return private/no-store responses under the booking rate limit:

| Route | Purpose |
| --- | --- |
| `GET /api/v1/gate/events` | Current authorized published events |
| `POST /api/v1/gate/inspect` | `{eventId, code}`; validate signature, event, paid state and worker-ready projection without changing entry |
| `POST /api/v1/gate/admit` | Same body, plus non-zero UUID `Idempotency-Key`; atomically record admission |
| `GET /api/v1/gate/events/{eventId}/admissions` | Latest 100 entries with all seats, operator and UTC timestamp |

`GateTicket.status`: **Ready** (preview only), **Admitted** (new entry committed), **AlreadyUsed** (refused; prior entry shown), **Replay** (same actor/key already committed; no new admission). The latter three are typed HTTP 200 outcomes, so clients must inspect the status rather than interpreting every 200 as permission to enter. Invalid/mismatched/unpaid/unready QR returns 404; revoked/unassigned permission 403; malformed key 400; key reuse for another admission 409; transient locking failure 503. Retry uncertain writes with exactly the same key and event/code. A new intent must use a new key.

The existing organizer `/tickets/validate` operation remains signature/readiness validation only; it never consumes admission. Gate entry must use `/gate/admit`. Existing signed tickets retain their original signing format and work without reissuance.

## Transaction, migration and recovery

`Admissions` has a primary key on OrderId, a unique `(ActorId, RequestKey)` index, order/operator foreign keys and the UTC admission timestamp. There is no delete/reset endpoint. Admission locks the paid order across all API instances; two devices cannot commit two rows. Same-key requests serialize before checking the order. A shared SQL management lock spans authorization and admission; permission/assignment changes hold the corresponding exclusive lock. This prevents a stale preview from bypassing a completed revocation, while independent admissions can proceed concurrently.

Apply `20261105075323_TicketAdmission` before the updated API. It adds an empty ledger without altering existing orders, payments or ticket signatures. Before migration, take a verified backup on E:. Once admissions exist, do not run Down: dropping the ledger would allow used tickets again. Keep admission rows and request keys for the entire ticket/re-entry/recovery horizon. A database restore can lose post-backup admission rows; close the gate and reconcile them before reopening. Restarting API/worker instances does not reset SQL admission state.

[Verification evidence](evidence/014-ticket-admission.md) records the tested commit, native/Compose race, permission boundaries, QR decoding and limitations.
