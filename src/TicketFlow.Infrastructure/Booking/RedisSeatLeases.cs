using StackExchange.Redis;
using TicketFlow.Domain.Common;

namespace TicketFlow.Infrastructure.Booking;

public sealed class RedisSeatLeases(IConnectionMultiplexer redis)
{
    // Ownership comparison prevents an expired holder from deleting its successor's lease.
    private const string ReleaseScript = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    public async Task<bool> AcquireAsync(SeatId seatId, HoldId holdId, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await redis.GetDatabase().StringSetAsync(Key(seatId), holdId.ToString(), lifetime, When.NotExists).WaitAsync(cancellationToken);
    }

    public async Task ReleaseAsync(SeatId seatId, HoldId holdId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await redis.GetDatabase().ScriptEvaluateAsync(ReleaseScript, [Key(seatId)], [holdId.ToString()]).WaitAsync(cancellationToken);
    }

    private static RedisKey Key(SeatId seatId) => "ticketflow:hold:" + seatId;
}
