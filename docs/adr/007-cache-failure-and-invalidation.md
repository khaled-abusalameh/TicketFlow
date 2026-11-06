# ADR 007: Cache read models, never the right to sell

Status: accepted for implementation; latency experiment pending. Date: 2026-10-30.

CachedEventCatalog decorates the SQL read model. Event details live for 60 seconds; seat snapshots for two seconds, both with small TTL jitter. Snapshot hold expiries remain explicit so clients use server time rather than treating cached Held as permanent. Every booking still consults transactional SQL inventory.

There are 64 bounded local single-flight stripes and a five-second Redis fill lease across instances. A follower polls for at most one second, then queries SQL rather than hanging behind a dead filler. Lua deletes only the fill owner's token. This adds a Redis roundtrip and modest head-of-line blocking when unrelated keys share a stripe, accepted to avoid an unbounded lock dictionary.

Invalidation increments a group version; data keys include the version captured before loading. Thus an old in-flight fill cannot repopulate the currently visible key. Version keys currently have no TTL, a deliberate metadata/storage trade-off; a bounded catalog and an explicit maintenance policy are required before an unbounded multi-tenant deployment.

Command transactions will emit durable invalidation events via the outbox. Until that integration is wired, these are standalone tested components, not a claim that the running skeleton has caching. Lost invalidation is bounded by each data TTL. Redis exceptions fall back to SQL and bypass cache for five seconds, with structured warnings. Cancellation remains cancellation, not an outage. The optional Redis reservation strategy has a different policy: fail closed, because a read-cache fallback does not authorize a sale.

## Amendment — 2026-11-06 event cancellation

Event details now consult SQL directly, and cached seat snapshots require an authoritative published-event check. This closes stale catalog access after cancellation even if cache invalidation fails. The original 60-second details-cache decision above is superseded; historical benchmark evidence remains unchanged. Booking/payment/admission additionally enforce the SQL event lifecycle lock.
