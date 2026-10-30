# Diagnose Redis failure

Read-model cache exceptions produce structured warnings and a five-second local bypass to SQL. The default SQL reservation strategy continues to arbitrate seats. The optional RedisTtl mode returns a retryable unavailable result, never a speculative successful reservation.

SignalR delivery retries through RabbitMQ while the backplane is down. Browser reconnect must reload a snapshot; Redis Pub/Sub is not a durable browser event log. Observe outbox age, seat retry/dead queues, SQL latency and connection-pool pressure while the cache is bypassed.

Restore Redis connectivity and inspect its memory/eviction settings. Do not flush the database as an outage workaround: it also contains hold leases and invalidation versions. SQL rowversion/sold fences still protect correctness after eviction or restart, but unnecessary cache flushes increase load. API readiness depends on migrated SQL, since broker/cache outages are designed to degrade asynchronously rather than remove every API instance.
