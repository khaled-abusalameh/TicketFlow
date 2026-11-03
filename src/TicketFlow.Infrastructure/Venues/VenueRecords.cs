namespace TicketFlow.Infrastructure.Venues;

public sealed class VenueRecord
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public bool Active { get; set; } = true;
}
public sealed class HallRecord
{
    public Guid Id { get; set; }
    public Guid VenueId { get; set; }
    public string Name { get; set; } = "";
    public int Rows { get; set; }
    public int Columns { get; set; }
    public string Tier { get; set; } = "";
    public int Revision { get; set; } = 1;
    public bool Active { get; set; } = true;
}
public sealed class VenueMembership
{
    public Guid VenueId { get; set; }
    public Guid UserId { get; set; }
    public string Permission { get; set; } = "Organizer";
}
public sealed class HallBooking
{
    public Guid EventId { get; set; }
    public Guid HallId { get; set; }
    public int HallRevision { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
}
public sealed class ManagementAuditRecord
{
    public Guid Id { get; set; }
    public Guid ActorId { get; set; }
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public DateTimeOffset At { get; set; }
}
