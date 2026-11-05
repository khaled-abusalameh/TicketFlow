using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.Infrastructure.Admission;

public sealed class SeatAdmissionRecord
{
    public OrderId OrderId { get; set; }
    public SeatId SeatId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RequestKey { get; set; }
    public DateTimeOffset AdmittedAt { get; set; }
}
internal sealed class SeatAdmissionConfiguration : IEntityTypeConfiguration<SeatAdmissionRecord>
{
    public void Configure(EntityTypeBuilder<SeatAdmissionRecord> b)
    {
        b.ToTable("SeatAdmissions"); b.HasKey(x => new { x.OrderId, x.SeatId });
        b.Property(x => x.OrderId).HasConversion(x => x.Value, x => new OrderId(x)).ValueGeneratedNever();
        b.Property(x => x.SeatId).HasConversion(x => x.Value, x => new SeatId(x)).ValueGeneratedNever();
        b.HasOne<OrderSeat>().WithMany().HasForeignKey(x => new { x.OrderId, x.SeatId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique(); b.HasIndex(x => x.AdmittedAt);
    }
}
