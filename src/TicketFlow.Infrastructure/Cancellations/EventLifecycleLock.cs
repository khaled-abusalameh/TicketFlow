using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;
namespace TicketFlow.Infrastructure.Cancellations;

internal static class EventLifecycleLock
{
    public static Task SharedAsync(TicketFlowDbContext db, EventId id, CancellationToken ct) => TakeAsync(db, id, "Shared", ct);
    public static Task ExclusiveAsync(TicketFlowDbContext db, EventId id, CancellationToken ct) => TakeAsync(db, id, "Exclusive", ct);
    private static async Task TakeAsync(TicketFlowDbContext db, EventId id, string mode, CancellationToken ct)
    {
        var resource = "ticketflow:event-lifecycle:" + id.Value;
        await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode={mode}, @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Event busy', 1;", ct);
    }
}
