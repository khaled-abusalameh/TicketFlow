using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Reporting;

public sealed record RevenueRow(DateTime WeekStart, Guid EventId, string Title, string Currency, decimal GrossRevenue, long RankWithinWeek, decimal RunningGross);
public sealed record ExportRequest(DateTimeOffset FromUtc, DateTimeOffset UntilUtc);
public sealed record ExportStatus(Guid Id, string Status, DateTimeOffset CreatedAt, string? Failure);
public interface IReportStore
{
    Task<Result<ExportStatus>> EnqueueAsync(Guid organizerId, ExportRequest request, CancellationToken cancellationToken);
    Task<ExportStatus?> StatusAsync(Guid id, Guid organizerId, CancellationToken cancellationToken);
    Task<string?> DownloadAsync(Guid id, Guid organizerId, CancellationToken cancellationToken);
}
