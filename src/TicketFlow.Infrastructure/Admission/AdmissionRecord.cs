using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Infrastructure.Admission;

public sealed class AdmissionRecord
{
    public OrderId OrderId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RequestKey { get; set; }
    public DateTimeOffset AdmittedAt { get; set; }
}
internal sealed class AdmissionConfiguration : IEntityTypeConfiguration<AdmissionRecord>
{
    public void Configure(EntityTypeBuilder<AdmissionRecord> builder)
    {
        builder.ToTable("Admissions");
        builder.HasKey(x => x.OrderId);
        builder.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique();
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.OrderId).HasConversion(x => x.Value, x => new OrderId(x)).ValueGeneratedNever();
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.AdmittedAt);
    }
}
