-- Gross settled sales, not net/refund accounting. Monday UTC weeks; currencies never mix.
WITH Weekly AS
(
    SELECT f.EventId, e.Title, f.Currency,
           DATEADD(day, -DATEDIFF(day, CONVERT(date, '19000101'), CONVERT(date, f.PaidAt)) % 7,
                   CONVERT(date, f.PaidAt)) AS WeekStart,
           SUM(f.Amount) AS GrossRevenue
    FROM dbo.RevenueFacts AS f
    INNER JOIN dbo.Events AS e ON e.Id = f.EventId
    WHERE e.OrganizerId = @OrganizerId AND e.IsDeleted = 0
      AND f.PaidAt >= @FromUtc AND f.PaidAt < @UntilUtc
    GROUP BY f.EventId, e.Title, f.Currency,
             DATEADD(day, -DATEDIFF(day, CONVERT(date, '19000101'), CONVERT(date, f.PaidAt)) % 7,
                     CONVERT(date, f.PaidAt))
)
SELECT TOP (10001) WeekStart, EventId, Title, Currency, GrossRevenue,
       DENSE_RANK() OVER (PARTITION BY WeekStart, Currency ORDER BY GrossRevenue DESC) AS RankWithinWeek,
       SUM(GrossRevenue) OVER (PARTITION BY EventId, Currency ORDER BY WeekStart ROWS UNBOUNDED PRECEDING) AS RunningGross
FROM Weekly
ORDER BY WeekStart, Currency, RankWithinWeek, EventId;
