using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace TicketFlow.Infrastructure.Caching;

public sealed class RedisReadCache(IConnectionMultiplexer redis, TimeProvider clock, ILogger<RedisReadCache> logger)
{
    private const int StripeCount = 64;
    private const string ReleaseLock = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";
    private readonly SemaphoreSlim[] stripes = Enumerable.Range(0, StripeCount).Select(_ => new SemaphoreSlim(1)).ToArray();
    private long bypassUntilUtcTicks;

    public async Task<T?> GetAsync<T>(string group, string item, TimeSpan ttl, Func<CancellationToken, Task<T?>> source, CancellationToken ct) where T : class
    {
        if (clock.GetUtcNow().UtcTicks < Interlocked.Read(ref bypassUntilUtcTicks)) return await source(ct);
        var stripe = stripes[(uint)StringComparer.Ordinal.GetHashCode(group + item) % StripeCount];
        await stripe.WaitAsync(ct);
        try
        {
            var db = redis.GetDatabase();
            // Incrementing the version on invalidation prevents an in-flight old fill from resurrecting stale data.
            var version = await db.StringGetAsync(VersionKey(group)).WaitAsync(ct);
            var key = $"ticketflow:cache:{group}:{item}:v{(version.IsNull ? "0" : version.ToString())}";
            var cached = await db.StringGetAsync(key).WaitAsync(ct);
            if (!cached.IsNull) return JsonSerializer.Deserialize<Envelope<T>>(cached.ToString())!.Value;

            var lockKey = (RedisKey)(key + ":fill");
            var token = Guid.NewGuid().ToString("N");
            var ownsFill = await db.StringSetAsync(lockKey, token, TimeSpan.FromSeconds(5), When.NotExists).WaitAsync(ct);
            if (!ownsFill)
            {
                // Bounded cross-instance stampede suppression. If the filler died, availability wins after one second.
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
                    cached = await db.StringGetAsync(key).WaitAsync(ct);
                    if (!cached.IsNull) return JsonSerializer.Deserialize<Envelope<T>>(cached.ToString())!.Value;
                }
                return await source(ct);
            }
            try
            {
                var value = await source(ct);
                var jittered = ttl + TimeSpan.FromMilliseconds(ttl.TotalMilliseconds * Random.Shared.NextDouble() * 0.1);
                await db.StringSetAsync(key, JsonSerializer.Serialize(new Envelope<T>(value)), jittered).WaitAsync(ct);
                return value;
            }
            finally
            {
                try { await db.ScriptEvaluateAsync(ReleaseLock, [lockKey], [token]).WaitAsync(ct); }
                catch (RedisException) { /* A fill lock is also bounded by its five-second TTL. */ }
            }
        }
        catch (RedisException error)
        {
            MarkUnavailable(error);
            return await source(ct);
        }
        catch (JsonException error)
        {
            logger.LogWarning(error, "Discarding incompatible cache data for group {CacheGroup}", group);
            await InvalidateAsync(group, ct);
            return await source(ct);
        }
        finally { stripe.Release(); }
    }

    public async Task InvalidateAsync(string group, CancellationToken ct)
    {
        try { await redis.GetDatabase().StringIncrementAsync(VersionKey(group)).WaitAsync(ct); }
        catch (RedisException error) { MarkUnavailable(error); }
    }

    private void MarkUnavailable(RedisException error)
    {
        Interlocked.Exchange(ref bypassUntilUtcTicks, clock.GetUtcNow().AddSeconds(5).UtcTicks);
        logger.LogWarning(error, "Redis read cache unavailable; SQL fallback active for five seconds");
    }

    private static RedisKey VersionKey(string group) => "ticketflow:cache-version:" + group;
    private sealed record Envelope<T>(T? Value);
}
