# Diagnose inventory lock waits or a deadlock

Correlate booking.busy responses with SQL error 1205/1222 and request trace IDs. Retrieve the system_health Extended Events deadlock graph in SQL Server tooling. Inspect the resources and lock acquisition order before adding retries.

```sql
SELECT session_id, blocking_session_id, wait_type, wait_time, wait_resource
FROM sys.dm_exec_requests
WHERE blocking_session_id <> 0 OR wait_type LIKE 'LCK%';
```

The booking order is request-idempotency lock, then seat lock. Payment finalization locks the seat before mutating its order/hold. Keep provider calls outside SQL transactions. Compare the default pessimistic strategy with the rowversion mode using the same workload; do not infer the better choice from one deadlock. A caller retries a busy result with the same idempotency key. Do not blindly kill SQL sessions; first establish the owner and rollback impact.
