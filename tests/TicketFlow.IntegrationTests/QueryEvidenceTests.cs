using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Benchmark")]
[Trait("Category", "Container")]
public sealed class QueryEvidenceTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task Million_seat_query_lab_records_real_plans_reads_and_equivalent_results()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var ct = timeout.Token;
        await using var db = fixture.CreateContext("TicketFlowBench");
        await db.Database.MigrateAsync(ct);
        var seed = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "seed-benchmark.sql"), ct);
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        await db.Database.ExecuteSqlRawAsync(seed, ct);
        var count = await db.Seats.LongCountAsync(ct);
        Assert.Equal(1_000_000, count);

        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("TICKETFLOW_EVIDENCE") ?? "artifacts/sql");
        Directory.CreateDirectory(directory);
        var measurements = new List<Measurement>();

        // Same matching rows. The first predicate prevents a direct label seek.
        var before = await MeasureAsync(connection, "label-before", "SELECT Label, Tier, PriceAmount FROM Seats WHERE SUBSTRING(Label, 3, 20) = N'9999' ORDER BY EventId", directory, ct);
        await ExecuteAsync(connection, "CREATE INDEX IX_Bench_Seats_Label ON Seats(Label) INCLUDE(EventId, Tier, PriceAmount)", ct);
        var after = await MeasureAsync(connection, "label-after", "SELECT Label, Tier, PriceAmount FROM Seats WHERE Label = N'S-9999' ORDER BY EventId", directory, ct);
        Assert.Equal(before.Rows, after.Rows);
        Assert.True(after.LogicalReads < before.LogicalReads);
        measurements.AddRange([before, after]);

        await using var eventCommand = new SqlCommand("SELECT TOP (1) Id FROM Events ORDER BY Slug", connection);
        var eventId = (Guid)(await eventCommand.ExecuteScalarAsync(ct))!;
        // Values are generated GUIDs from this isolated test; use SQL parameters in application queries.
        var eventLiteral = eventId.ToString("D", CultureInfo.InvariantCulture);
        var lookupSql = $"SELECT Label, Tier, PriceAmount FROM Seats WHERE EventId = '{eventLiteral}' AND Label >= N'S-1' AND Label < N'S-2' ORDER BY Label";
        before = await MeasureAsync(connection, "cover-before", lookupSql, directory, ct);
        await ExecuteAsync(connection, "CREATE UNIQUE INDEX IX_Seats_EventId_Label ON Seats(EventId, Label) INCLUDE(Tier, PriceAmount) WITH (DROP_EXISTING = ON)", ct);
        after = await MeasureAsync(connection, "cover-after", lookupSql, directory, ct);
        Assert.Equal(before.Rows, after.Rows);
        Assert.True(after.LogicalReads < before.LogicalReads);
        measurements.AddRange([before, after]);

        await using var cursorCommand = new SqlCommand($"SELECT Label FROM Seats WHERE EventId = '{eventLiteral}' ORDER BY Label OFFSET 8999 ROWS FETCH NEXT 1 ROWS ONLY", connection);
        var cursor = (string)(await cursorCommand.ExecuteScalarAsync(ct))!;
        // Cursor comes from the seed's fixed S-N label alphabet; never interpolate user input this way.
        Assert.Matches("^S-[0-9]+$", cursor);
        before = await MeasureAsync(connection, "offset-before", $"SELECT Label, Tier, PriceAmount FROM Seats WHERE EventId = '{eventLiteral}' ORDER BY Label OFFSET 9000 ROWS FETCH NEXT 50 ROWS ONLY", directory, ct);
        after = await MeasureAsync(connection, "keyset-after", $"SELECT TOP (50) Label, Tier, PriceAmount FROM Seats WHERE EventId = '{eventLiteral}' AND Label > N'{cursor}' ORDER BY Label", directory, ct);
        Assert.Equal(before.Rows, after.Rows);
        Assert.Equal(50, after.Rows.Count);
        Assert.True(after.LogicalReads < before.LogicalReads);
        measurements.AddRange([before, after]);

        var report = new { SeededSeats = count, Engine = connection.ServerVersion, Measurements = measurements.Select(x => new { x.Name, x.LogicalReads, RowCount = x.Rows.Count }) };
        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), ct);
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Measurement> MeasureAsync(SqlConnection connection, string name, string sql, string directory, CancellationToken ct)
    {
        var messages = new List<string>();
        void Capture(object sender, SqlInfoMessageEventArgs args) => messages.Add(args.Message);
        connection.InfoMessage += Capture;
        var rows = new List<string>();
        var plans = new List<string>();
        try
        {
            await using var command = new SqlCommand("SET STATISTICS IO ON; SET STATISTICS XML ON; " + sql + "; SET STATISTICS XML OFF; SET STATISTICS IO OFF;", connection) { CommandTimeout = 300 };
            await using var reader = await command.ExecuteReaderAsync(ct);
            do
            {
                while (await reader.ReadAsync(ct))
                {
                    if (reader.FieldCount == 1 && reader.GetName(0).Contains("Showplan", StringComparison.OrdinalIgnoreCase))
                        plans.Add(reader.GetString(0));
                    else
                        rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
                }
            } while (await reader.NextResultAsync(ct));
        }
        finally { connection.InfoMessage -= Capture; }
        Assert.NotEmpty(plans);
        var reads = messages.SelectMany(message => Regex.Matches(message, @"logical reads (\d+)").Cast<Match>())
            .Sum(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        await File.WriteAllTextAsync(Path.Combine(directory, name + ".sql"), sql, ct);
        await File.WriteAllTextAsync(Path.Combine(directory, name + ".sqlplan"), plans[0], ct);
        await File.WriteAllLinesAsync(Path.Combine(directory, name + "-io.txt"), messages, ct);
        return new Measurement(name, reads, rows);
    }

    private sealed record Measurement(string Name, int LogicalReads, List<string> Rows);
}
