-- Read-only aggregate health. No reasons, customer details, QR or payment references.
SET NOCOUNT ON;
SET LOCK_TIMEOUT 2000;
SET DEADLOCK_PRIORITY LOW;
SELECT COUNT_BIG(*) AS EventCancellations, MIN(RequestedAt) AS OldestRequest FROM dbo.EventCancellations;
SELECT CASE WHEN PreparedAt IS NULL THEN 'Pending' ELSE 'Prepared' END AS Preparation,
       COUNT_BIG(*) AS Items, MAX(Attempts) AS MaxAttempts, MIN(CASE WHEN PreparedAt IS NULL THEN RetryAt END) AS NextRetry
FROM dbo.EventCancellationItems GROUP BY CASE WHEN PreparedAt IS NULL THEN 'Pending' ELSE 'Prepared' END;
SELECT 'Whole' AS RefundKind, COUNT_BIG(*) AS PendingRefunds, MAX(r.Attempts) AS MaxAttempts
FROM dbo.Cancellations r JOIN dbo.EventCancellationItems i ON i.OrderId=r.OrderId WHERE r.CompletedAt IS NULL
UNION ALL
SELECT 'Seat', COUNT_BIG(*), MAX(r.Attempts)
FROM dbo.SeatCancellations r JOIN dbo.EventCancellationItems i ON i.OrderId=r.OrderId WHERE r.CompletedAt IS NULL;
