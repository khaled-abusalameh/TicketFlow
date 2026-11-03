-- Read-only operational inventory. It never deletes or changes application data.
SET NOCOUNT ON;
SET LOCK_TIMEOUT 2000;
SET DEADLOCK_PRIORITY LOW;
DECLARE @now datetimeoffset = SYSUTCDATETIME();
SELECT 'RefreshFamilies' AS RecordType, COUNT_BIG(*) AS Total,
       SUM(CONVERT(bigint, CASE WHEN ExpiresAt < DATEADD(day,-7,@now) THEN 1 ELSE 0 END)) AS ExpiredBeyondGrace
FROM dbo.RefreshFamilies;
SELECT 'RefreshCredentials' AS RecordType, COUNT_BIG(*) AS Total FROM dbo.RefreshCredentials;
SELECT Status, COUNT_BIG(*) AS Jobs, MIN(CreatedAt) AS OldestCreation FROM dbo.ReportJobs GROUP BY Status;
SELECT CASE WHEN PublishedAt IS NULL THEN 'Pending' ELSE 'Published' END AS Publication,
       COUNT_BIG(*) AS Messages, MIN(OccurredAt) AS OldestOccurrence, MAX(Attempts) AS MaxAttempts
FROM dbo.Outbox GROUP BY CASE WHEN PublishedAt IS NULL THEN 'Pending' ELSE 'Published' END;
SELECT Consumer, COUNT_BIG(*) AS Receipts, MIN(ProcessedAt) AS Oldest FROM dbo.Inbox GROUP BY Consumer;
SELECT Operation, COUNT_BIG(*) AS Records, MIN(CreatedAt) AS Oldest FROM dbo.IdempotencyRecords GROUP BY Operation;
SELECT OBJECT_NAME(p.object_id) AS TableName, SUM(p.used_page_count)*8.0/1024 AS UsedMiB
FROM sys.dm_db_partition_stats p
WHERE OBJECT_NAME(p.object_id) IN ('ReportJobs','RefreshFamilies','RefreshCredentials','Outbox','Inbox','IdempotencyRecords','Tickets','Notifications','RevenueFacts')
GROUP BY p.object_id ORDER BY UsedMiB DESC;
