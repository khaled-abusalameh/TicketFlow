using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Caching;
using TicketFlow.Infrastructure.Catalog;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Benchmark")]
[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class CacheEvidenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Record_uncached_and_cached_500_seat_snapshot_latency_without_assuming_a_winner()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var ct = timeout.Token;
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), "cache-lab-" + Guid.NewGuid().ToString("N"), "Amman After Hours", "The Courtyard", now.AddDays(20), now).Value;
        Assert.True(show.Publish(500, now).IsSuccess);
        await using (var db = fixture.CreateContext())
        {
            db.Events.Add(show);
            db.Seats.AddRange(Enumerable.Range(1, 500).Select(i => Seat.Create(show.Id, "A-" + i, "Stalls", Money.Create(35, "JOD").Value).Value));
            await db.SaveChangesAsync(ct);
        }
        var sql = new SqlEventCatalog(new Factory(fixture));
        var cache = new RedisReadCache(fixture.Redis, TimeProvider.System, NullLogger<RedisReadCache>.Instance);
        var cached = new CachedEventCatalog(sql, cache);
        for (var warmup = 0; warmup < 10; warmup++)
        {
            await sql.SeatsAsync(show.Id.Value, ct);
            await cached.SeatsAsync(show.Id.Value, ct);
        }
        var expected = await sql.SeatsAsync(show.Id.Value, ct);
        var actual = await cached.SeatsAsync(show.Id.Value, ct);
        Assert.Equal(expected!.Seats, actual!.Seats);
        const int samples = 250;
        var directMs = new double[samples];
        var cachedMs = new double[samples];
        // Alternate order to limit systematic first/second bias. This is a single-client micro-workload, not a load test.
        for (var i = 0; i < samples; i++)
        {
            if (i % 2 == 0)
            {
                directMs[i] = await MeasureAsync(() => sql.SeatsAsync(show.Id.Value, ct));
                cachedMs[i] = await MeasureAsync(() => cached.SeatsAsync(show.Id.Value, ct));
            }
            else
            {
                cachedMs[i] = await MeasureAsync(() => cached.SeatsAsync(show.Id.Value, ct));
                directMs[i] = await MeasureAsync(() => sql.SeatsAsync(show.Id.Value, ct));
            }
        }
        Array.Sort(directMs);
        Array.Sort(cachedMs);
        var report = new
        {
            Seats = 500,
            Samples = samples,
            Runtime = RuntimeInformation.FrameworkDescription,
            OS = RuntimeInformation.OSDescription,
            Environment.ProcessorCount,
            AvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            Direct = new { MedianMs = directMs[samples / 2], P95Ms = directMs[(int)(samples * 0.95) - 1] },
            Cached = new { MedianMs = cachedMs[samples / 2], P95Ms = cachedMs[(int)(samples * 0.95) - 1] },
        };
        var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("TICKETFLOW_EVIDENCE") ?? "artifacts/sql");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "cache-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), ct);
    }

    private static async Task<double> MeasureAsync<T>(Func<Task<T>> action)
    {
        var start = Stopwatch.GetTimestamp();
        await action();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
    }
}
