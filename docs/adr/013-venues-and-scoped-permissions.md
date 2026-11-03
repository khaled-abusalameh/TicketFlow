# ADR 013: Venue ownership, reusable halls and database-authoritative approval

Status: accepted, 2026-11-03.

Public organizer self-registration and free-form per-event seating did not model who owns a theatre or who may use its halls. Introduce Venues, Halls, VenueMemberships, HallBookings and ManagementAudit, plus administrator/venue-manager capabilities on registered users. Keep the existing customer/organizer token contract and expose authoritative management capabilities through a separate endpoint.

Global approval and venue scope are separate. Administrators approve account duties; only administrators appoint scoped managers; scoped managers assign approved organizers. Resource reads and mutations evaluate current database state. Organizer authorization uses SQL rather than stale JWT role claims. Public registration cannot grant privileged access. The first administrator requires a local operator command against an existing account; no HTTP bootstrap or default credential is provided.

Hall layouts have optimistic revisions and rectangular labelled seats. Event creation checks the revision, active state, scope and non-overlapping start/end interval, then copies seat inventory. Changes to the reusable layout do not mutate historical seats or paid orders. A transaction-scoped management application lock serializes administrative writes, including approval/revocation and interval arbitration. It is intentionally coarse and can be partitioned only after measured need and a proven lock-ordering design.

Costs: one additional permission database read on organizer requests, a shared administrative write lock, bounded lists without general pagination, storage for snapshots/audit and a semantic client migration away from self-assigned organizer roles/free-form creation. Drafts reserve hall time until a later explicit cancellation/release workflow is implemented. Old events are preserved without inventing theatre ownership. Event-owner checks continue to govern existing event operations; venue grant removal only prevents new allocations.

No hierarchy of unrelated service classes, generic repository or new messaging bus is introduced. Gate admission, multi-seat orders and paid cancellation are separate workflows and remain outside this change.
