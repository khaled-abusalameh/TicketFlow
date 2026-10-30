using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TicketFlow.Application.Catalog;

namespace TicketFlow.Infrastructure.Realtime;

public sealed record SeatChange(Guid EventId, SeatView Seat, DateTimeOffset ServerTime);

public interface ISeatClient
{
    Task SeatChanged(SeatChange change);
}

[Authorize]
public sealed class SeatHub(IEventCatalog catalog) : Hub<ISeatClient>
{
    public async Task<SeatMap> JoinEvent(Guid eventId)
    {
        if (eventId == Guid.Empty || await catalog.FindAsync(eventId, Context.ConnectionAborted) is null)
            throw new HubException("This event is not available.");
        // One viewed event per connection bounds group membership and avoids leaking abandoned subscriptions.
        if (Context.Items.TryGetValue("event", out var previous) && previous is Guid old)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(old), Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(eventId), Context.ConnectionAborted);
        Context.Items["event"] = eventId;
        return await catalog.SeatsAsync(eventId, Context.ConnectionAborted) ?? throw new HubException("This event is no longer available.");
    }

    public static string Group(Guid eventId) => "event:" + eventId.ToString("D");
}
