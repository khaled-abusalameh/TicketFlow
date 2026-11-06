using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed class EventCancellationRecord
{
    public EventId EventId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RequestKey { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset RequestedAt { get; set; }
}
public sealed class EventCancellationItem
{
    public EventId EventId { get; set; }
    public OrderId OrderId { get; set; }
    public DateTimeOffset? PreparedAt { get; set; }
    public DateTimeOffset RetryAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
internal sealed class EventCancellationConfiguration : IEntityTypeConfiguration<EventCancellationRecord>
{
    public void Configure(EntityTypeBuilder<EventCancellationRecord> b)
    {
        b.ToTable("EventCancellations"); b.HasKey(x => x.EventId);
        b.Property(x => x.EventId).HasConversion(x => x.Value, x => new EventId(x)).ValueGeneratedNever();
        b.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique(); b.Property(x => x.Reason).HasMaxLength(300);
    }
}
internal sealed class EventCancellationItemConfiguration : IEntityTypeConfiguration<EventCancellationItem>
{
    public void Configure(EntityTypeBuilder<EventCancellationItem> b)
    {
        b.ToTable("EventCancellationItems"); b.HasKey(x => new { x.EventId, x.OrderId });
        b.Property(x => x.EventId).HasConversion(x => x.Value, x => new EventId(x)).ValueGeneratedNever();
        b.Property(x => x.OrderId).HasConversion(x => x.Value, x => new OrderId(x)).ValueGeneratedNever();
        b.HasOne<EventCancellationRecord>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PreparedAt, x.RetryAt }); b.Property(x => x.LastError).HasMaxLength(300);
    }
}
