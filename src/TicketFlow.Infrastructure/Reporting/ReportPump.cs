using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Reporting;

public sealed class ReportPump(IDbContextFactory<TicketFlowDbContext> contexts, ILogger<ReportPump> logger)
{
    public async Task<bool> RunOneAsync(CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var jobs = await db.Set<ReportJob>().FromSqlRaw("SELECT TOP (1) * FROM dbo.ReportJobs WITH (UPDLOCK, READPAST, ROWLOCK) WHERE Status='Queued' ORDER BY CreatedAt, Id").ToListAsync(ct);
        var job = jobs.SingleOrDefault();
        if (job is null) return false;
        try
        {
            db.Database.SetCommandTimeout(TimeSpan.FromSeconds(30));
            var rows = await SqlRevenueReports.ReadAsync(db, job.OrganizerId, job.FromUtc, job.UntilUtc, ct);
            if (rows.Count > 10_000) { job.Status = ExportStates.Failed; job.Failure = "The export is too large. Choose a smaller date range."; }
            else
            {
                var csv = new StringBuilder("Week,EventId,Title,Currency,GrossRevenue,RankWithinWeek,RunningGross\r\n");
                foreach (var row in rows) csv.AppendJoin(',', row.WeekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.EventId,
                    CsvCell(row.Title), row.Currency, row.GrossRevenue.ToString(CultureInfo.InvariantCulture), row.RankWithinWeek,
                    row.RunningGross.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                job.Csv = csv.ToString();
                job.Status = ExportStates.Ready;
            }
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(error, "Report {ReportId} failed", job.Id);
            job.Status = ExportStates.Failed;
            job.Failure = "The report could not be generated. Try a smaller date range.";
        }
        // A crash before commit leaves a queued job; no partially written download becomes visible.
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static string CsvCell(string text)
    {
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0], StringComparison.Ordinal)) text = "'" + text;
        return '"' + text.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }
}
