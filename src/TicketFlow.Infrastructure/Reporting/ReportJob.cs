namespace TicketFlow.Infrastructure.Reporting;

public static class ExportStates
{
    public const string Queued = "Queued";
    public const string Ready = "Ready";
    public const string Failed = "Failed";
}

public sealed class ReportJob
{
    public Guid Id { get; init; }
    public Guid OrganizerId { get; init; }
    public DateTimeOffset FromUtc { get; init; }
    public DateTimeOffset UntilUtc { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string Status { get; set; } = ExportStates.Queued;
    public string? Csv { get; set; }
    public string? Failure { get; set; }
}
