using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TicketFlow.Application.Reporting;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Reporting;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class RevenueReportTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Weekly_rank_and_running_totals_do_not_mix_currencies_or_other_organizers()
    {
        var owner = CustomerId.New();
        var first = NewEvent(owner, "=Formula-like title");
        var other = NewEvent(owner, "Amman Live");
        var foreign = NewEvent(CustomerId.New(), "Another organizer");
        var monday = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        await using var db = fixture.CreateContext();
        db.AddRange(first, other, foreign);
        db.AddRange(Fact(first.Id, 30, "JOD", monday), Fact(first.Id, 40, "JOD", monday.AddDays(7)),
            Fact(first.Id, 999, "USD", monday), Fact(other.Id, 50, "JOD", monday), Fact(foreign.Id, 5000, "JOD", monday));
        await db.SaveChangesAsync(CancellationToken.None);
        var rows = await SqlRevenueReports.ReadAsync(db, owner.Value, monday.AddDays(-1), monday.AddDays(14), CancellationToken.None);
        Assert.Equal(4, rows.Count);
        var firstJod = rows.Where(x => x.EventId == first.Id.Value && x.Currency == "JOD").OrderBy(x => x.WeekStart).ToArray();
        Assert.Equal(2, firstJod[0].RankWithinWeek);
        Assert.Equal(70, firstJod[1].RunningGross);
        Assert.Equal(999, rows.Single(x => x.Currency == "USD").RunningGross);
        Assert.DoesNotContain(rows, x => x.EventId == foreign.Id.Value);
        Assert.All(rows, row => Assert.Equal(DayOfWeek.Monday, row.WeekStart.DayOfWeek));

        var store = new SqlReportStore(new Factory(fixture), TimeProvider.System);
        var queued = await store.EnqueueAsync(owner.Value, new ExportRequest(monday.AddDays(-1), monday.AddDays(14)), CancellationToken.None);
        Assert.True(queued.IsSuccess);
        var pump = new ReportPump(new Factory(fixture), NullLogger<ReportPump>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while ((await store.StatusAsync(queued.Value.Id, owner.Value, timeout.Token))!.Status == ExportStates.Queued)
            await pump.RunOneAsync(timeout.Token);
        var csv = await store.DownloadAsync(queued.Value.Id, owner.Value, timeout.Token);
        Assert.NotNull(csv);
        Assert.Contains("\"'=Formula-like title\"", csv);
        Assert.Null(await store.DownloadAsync(queued.Value.Id, Guid.NewGuid(), timeout.Token));
    }

    [Fact]
    public async Task Export_returns_202_with_an_owner_scoped_status_resource()
    {
        await using var host = new ConfiguredApiFactory(fixture);
        using var http = host.CreateClient();
        var tokens = host.Services.GetRequiredService<JwtTokens>();
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Organizer").Token);
        using var accepted = await http.PostAsJsonAsync("/api/v1/reports", new ExportRequest(DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.NotNull(accepted.Headers.Location);
        using var status = await http.GetAsync(accepted.Headers.Location, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        http.DefaultRequestHeaders.Authorization = new("Bearer", tokens.Issue(Guid.NewGuid(), "Organizer").Token);
        using var stranger = await http.GetAsync(accepted.Headers.Location, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    private static Event NewEvent(CustomerId owner, string title) => Event.Schedule(owner, "report-" + Guid.NewGuid().ToString("N"), title,
        "The Courtyard", DateTimeOffset.UtcNow.AddDays(30), DateTimeOffset.UtcNow).Value;
    private static RevenueFact Fact(EventId show, decimal amount, string currency, DateTimeOffset at)
        => new() { OrderId = Guid.NewGuid(), EventId = show.Value, Amount = amount, Currency = currency, PaidAt = at };
    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
    }
}
