using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Testcontainers.Redis;
using TicketFlow.Infrastructure.Caching;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class CacheTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Two_instances_coalesce_simultaneous_cache_misses()
    {
        var caches = new[] { NewCache(), NewCache() };
        var calls = 0;
        var group = Guid.NewGuid().ToString();
        async Task<Value?> Source(CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            await Task.Delay(100, ct);
            return new Value("fresh");
        }
        var reads = Enumerable.Range(0, 100).Select(i => caches[i % 2].GetAsync(group, "detail", TimeSpan.FromMinutes(1), Source, CancellationToken.None));
        var results = await Task.WhenAll(reads);
        Assert.All(results, value => Assert.Equal("fresh", value!.Text));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Invalidation_during_a_fill_does_not_resurrect_old_data()
    {
        var cache = NewCache();
        var group = Guid.NewGuid().ToString();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldRead = cache.GetAsync<Value>(group, "detail", TimeSpan.FromMinutes(1), async ct =>
        {
            started.SetResult();
            await release.Task.WaitAsync(ct);
            return new Value("old");
        }, CancellationToken.None);
        await started.Task;
        await cache.InvalidateAsync(group, CancellationToken.None);
        release.SetResult();
        await oldRead;
        var next = await cache.GetAsync<Value>(group, "detail", TimeSpan.FromMinutes(1), _ => Task.FromResult<Value?>(new("new")), CancellationToken.None);
        Assert.Equal("new", next!.Text);
    }

    [Fact]
    public async Task A_stopped_redis_server_falls_back_to_the_source_without_a_500()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var server = new RedisBuilder("redis:8.10.3-alpine").Build();
        await server.StartAsync(timeout.Token);
        var options = ConfigurationOptions.Parse(server.GetConnectionString());
        options.AbortOnConnectFail = false;
        options.AsyncTimeout = 250;
        using var connection = await ConnectionMultiplexer.ConnectAsync(options);
        await server.StopAsync(timeout.Token);
        var cache = new RedisReadCache(connection, TimeProvider.System, NullLogger<RedisReadCache>.Instance);
        var result = await cache.GetAsync<Value>(Guid.NewGuid().ToString(), "detail", TimeSpan.FromSeconds(1), _ => Task.FromResult<Value?>(new("sql")), CancellationToken.None);
        Assert.Equal("sql", result!.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Utf8_reader_preserves_legacy_unicode_and_negative_cache_entries(bool missing)
    {
        var group = Guid.NewGuid().ToString();
        var payload = missing ? "{\"Value\":null}" : "{\"Value\":{\"Text\":\"أهلاً — Amman 🎟\"}}";
        await fixture.Redis.GetDatabase().StringSetAsync($"ticketflow:cache:{group}:detail:v0", payload, TimeSpan.FromMinutes(1));
        var value = await NewCache().GetAsync<Value>(group, "detail", TimeSpan.FromMinutes(1),
            _ => throw new InvalidOperationException("A valid legacy cache entry must not hit SQL"), CancellationToken.None);
        if (missing) Assert.Null(value);
        else Assert.Equal("أهلاً — Amman 🎟", value!.Text);
    }
    private RedisReadCache NewCache() => new(fixture.Redis, TimeProvider.System, NullLogger<RedisReadCache>.Instance);
    private sealed record Value(string Text);
}
