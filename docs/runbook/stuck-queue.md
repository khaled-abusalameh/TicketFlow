# Diagnose a stuck delivery

Check worker logs by MessageId and trace ID. Compare ready/unacked counts in RabbitMQ Management; a growing unacked count suggests a slow handler or blocked SQL transaction, while ready growth with no consumers suggests a stopped worker. A .dead queue contains quarantined payloads; inspect the failure type and event schema before replaying.

```sql
SELECT Kind, COUNT_BIG(*) AS Pending, MIN(OccurredAt) AS Oldest,
       MAX(Attempts) AS MaxAttempts
FROM dbo.Outbox WHERE PublishedAt IS NULL GROUP BY Kind;

SELECT TOP (50) Id, Kind, OccurredAt, Attempts, NextAttemptAt
FROM dbo.Outbox WHERE PublishedAt IS NULL ORDER BY OccurredAt;
```

Verify broker connectivity and publisher confirms, then SQL readiness and locks. Do not mark outbox rows published by hand or purge a queue to make dashboards green. Restarting the worker is safe under the tested inbox/business-key constraints. Before any production replay, validate the schema and resolve the original failure; duplicates are expected, unsafe duplicate effects are not.
