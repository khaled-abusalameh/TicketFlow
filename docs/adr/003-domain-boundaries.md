# ADR 003: Inventory ownership and order lifecycle

Status: accepted. Date: 2026-10-30.

Seat owns the current hold and permanent sale reference. Hold owns customer identity, expiry and consumption. Order owns its immutable quoted total and permitted payment transitions. A future application transaction must persist these changes together; entity methods alone are not a distributed concurrency guarantee.

Ten-minute holds expire at `now >= ExpiresAt`. No background cleanup is required to make that boundary effective. A stale release must carry the old hold ID and must not clear a newer hold. Redis TTL alone cannot authorize a sale; the durable inventory fence remains necessary even in the Redis strategy.

The State pattern makes Pending/Paid/Cancelled/Expired transitions explicit. A paid order cannot simply expire or cancel: it needs a confirmed refund. Cancelled and Expired are terminal. The downside is extra types for a small lifecycle; retain them here because transition behavior is a stated requirement and is independently tested.

Money is an immutable record with normalized currency and decimal precision validation. It supports JOD (three decimal places), USD and EUR (two); unsupported currencies fail explicitly. Records supply matching structural equality and hash semantics, proven with a HashSet test. IDs are distinct record structs; factories reject empty values at aggregate boundaries.

Expected invalid inputs and state conflicts return Result. Accessing Value on a failed Result or loading an unknown persisted enum is a programmer/data-integrity exception. A plain `if` for expiry is deliberately preferred over a policy class: no independent policy variation exists.
