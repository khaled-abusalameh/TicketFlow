-- Deliberately large synthetic inventory for query/load experiments.
-- Run ONLY against a disposable database named TicketFlowBench after applying migrations.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'TicketFlowBench'
    THROW 51000, 'The benchmark seed requires the disposable TicketFlowBench database.', 1;
IF EXISTS (SELECT 1 FROM dbo.Events)
    THROW 51001, 'Use an empty migrated benchmark database. This script never deletes data.', 1;

BEGIN TRANSACTION;
CREATE TABLE #Events (Ordinal int NOT NULL PRIMARY KEY, Id uniqueidentifier NOT NULL);
;WITH Digits AS (SELECT n FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) v(n))
INSERT #Events SELECT a.n * 10 + b.n, NEWID() FROM Digits a CROSS JOIN Digits b;

INSERT dbo.Events (Id, OrganizerId, Slug, Title, Venue, StartsAt, Status, IsDeleted)
SELECT Id, NEWID(), CONCAT('courtyard-session-', Ordinal), CONCAT(N'Courtyard Sessions / ', Ordinal + 1),
       N'The Courtyard, Amman', DATEADD(day, Ordinal, CAST('2030-06-01T18:00:00+00:00' AS datetimeoffset)), 1, 0
FROM #Events;

;WITH Digits AS (SELECT n FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) v(n)),
Numbers AS (
    SELECT a.n + 10*b.n + 100*c.n + 1000*d.n + 10000*e.n + 100000*f.n AS n
    FROM Digits a CROSS JOIN Digits b CROSS JOIN Digits c
    CROSS JOIN Digits d CROSS JOIN Digits e CROSS JOIN Digits f
)
INSERT dbo.Seats (Id, EventId, Label, Tier, PriceAmount, PriceCurrency, ActiveHoldId, HoldExpiresAt, SoldOrderId)
SELECT NEWID(), ev.Id, CONCAT(N'S-', n / 100 + 1),
       CASE WHEN n % 3 = 0 THEN N'Front row' WHEN n % 3 = 1 THEN N'Stalls' ELSE N'Balcony' END,
       CAST(18 + n % 40 AS decimal(12,3)), 'JOD', NULL, NULL, NULL
FROM Numbers JOIN #Events ev ON ev.Ordinal = n % 100;
COMMIT;

SELECT COUNT_BIG(*) AS SeededEvents FROM dbo.Events;
SELECT COUNT_BIG(*) AS SeededSeats FROM dbo.Seats;
-- Expected shape: 100 events and 1,000,000 seats. This is an expected count, not a measured result.
