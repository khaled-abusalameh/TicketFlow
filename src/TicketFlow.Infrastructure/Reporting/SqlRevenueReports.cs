using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Reporting;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Reporting;

public static class SqlRevenueReports
{
    public static async Task<List<RevenueRow>> ReadAsync(TicketFlowDbContext db, Guid organizerId, DateTimeOffset from, DateTimeOffset until, CancellationToken ct)
    {
        await using var resource = typeof(SqlRevenueReports).Assembly.GetManifestResourceStream("TicketFlow.WeeklyRevenue.sql")
            ?? throw new InvalidOperationException("Weekly revenue SQL resource is missing.");
        using var reader = new StreamReader(resource);
        var sql = await reader.ReadToEndAsync(ct);
        return await db.Database.SqlQueryRaw<RevenueRow>(sql,
            new SqlParameter("@OrganizerId", organizerId), new SqlParameter("@FromUtc", from), new SqlParameter("@UntilUtc", until)).ToListAsync(ct);
    }
}
