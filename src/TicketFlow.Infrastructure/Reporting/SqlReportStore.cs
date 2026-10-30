using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Reporting;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Reporting;

public sealed class SqlReportStore(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : IReportStore
{
    public async Task<Result<ExportStatus>> EnqueueAsync(Guid organizerId, ExportRequest request, CancellationToken cancellationToken)
    {
        if (organizerId == Guid.Empty || request.UntilUtc <= request.FromUtc || request.UntilUtc - request.FromUtc > TimeSpan.FromDays(366))
            return Result<ExportStatus>.Failure("report.validation", "Choose an increasing UTC date range of at most 366 days.");
        var job = new ReportJob { Id = Guid.NewGuid(), OrganizerId = organizerId, FromUtc = request.FromUtc.ToUniversalTime(), UntilUtc = request.UntilUtc.ToUniversalTime(), CreatedAt = clock.GetUtcNow() };
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.Add(job);
        await db.SaveChangesAsync(cancellationToken);
        return Result<ExportStatus>.Success(new ExportStatus(job.Id, job.Status, job.CreatedAt, null));
    }

    public async Task<ExportStatus?> StatusAsync(Guid id, Guid organizerId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReportJob>().Where(x => x.Id == id && x.OrganizerId == organizerId)
            .Select(x => new ExportStatus(x.Id, x.Status, x.CreatedAt, x.Failure)).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<string?> DownloadAsync(Guid id, Guid organizerId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Set<ReportJob>().Where(x => x.Id == id && x.OrganizerId == organizerId && x.Status == ExportStates.Ready)
            .Select(x => x.Csv).SingleOrDefaultAsync(cancellationToken);
    }
}
