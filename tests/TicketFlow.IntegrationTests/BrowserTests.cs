using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Trait("Category", "Browser")]
[Collection("SQL Server")]
public sealed class BrowserTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Two_real_browser_sessions_compete_for_one_SQL_seat_and_only_one_order_is_paid()
    {
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), "browser-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        var seats = Enumerable.Range(0, 500).Select(i => Seat.Create(show.Id, $"{(char)('A' + i / 20)}{i % 20 + 1:00}", "Stalls", Money.Create(35, "JOD").Value).Value).ToArray();
        show.Publish(seats.Length, now);
        await using var db = fixture.CreateContext();
        db.Add(show);
        db.AddRange(seats);
        await db.SaveChangesAsync(CancellationToken.None);
        await using var host = new ConfiguredApiFactory(fixture);
        host.UseKestrel(5057);
        using var client = host.CreateClient();

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "TicketFlow.slnx"))) root = root.Parent;
        var web = Path.Combine(root?.FullName ?? throw new InvalidOperationException("Repository root was not found."), "web");
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = web,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine(web, "node_modules", "@playwright", "test", "cli.js"));
        start.ArgumentList.Add("test");
        start.ArgumentList.Add("e2e/live.spec.ts");
        start.ArgumentList.Add("--reporter=line");
        start.Environment["TICKETFLOW_LIVE"] = "1";
        start.Environment["TICKETFLOW_LIVE_EVENT"] = show.Id.Value.ToString();
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Playwright did not start.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            Assert.True(process.ExitCode == 0, await output + Environment.NewLine + await errors);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        var orders = await db.Orders.AsNoTracking().Where(x => x.EventId == show.Id).ToArrayAsync(CancellationToken.None);
        Assert.Equal(OrderStatus.Paid, Assert.Single(orders).Status);
        var sold = await db.Seats.AsNoTracking().Where(x => x.EventId == show.Id && x.SoldOrderId != null).ToArrayAsync(CancellationToken.None);
        Assert.Equal("A01", Assert.Single(sold).Label);
        Assert.Equal(orders[0].Id, sold[0].SoldOrderId);
    }
}

