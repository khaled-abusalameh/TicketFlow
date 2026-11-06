using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.Infrastructure.Cancellations;

public sealed class SeatCancellationRecord
{
    public Guid Id { get; set; }
    public SeatId SeatId { get; set; }
    public OrderId OrderId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RequestKey { get; set; }
    public string Reason { get; set; } = "";
    public decimal RefundAmount { get; set; }
    public string Currency { get; set; } = "";
    public string? PaymentReference { get; set; }
    public string? RefundReference { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset RetryAt { get; set; }
    public DateTimeOffset? LeaseCleanupAt { get; set; }
    public int Attempts { get; set; }
}
internal sealed class SeatCancellationConfiguration : IEntityTypeConfiguration<SeatCancellationRecord>
{
    public void Configure(EntityTypeBuilder<SeatCancellationRecord> b)
    {
        b.ToTable("SeatCancellations"); b.HasKey(x => new { x.OrderId, x.SeatId });
        b.Property(x => x.SeatId).HasConversion(x => x.Value, x => new SeatId(x)).ValueGeneratedNever();
        b.HasIndex(x => x.Id).IsUnique();
        b.Property(x => x.OrderId).HasConversion(x => x.Value, x => new OrderId(x)).ValueGeneratedNever();
        b.HasOne<OrderSeat>().WithMany().HasForeignKey(x => new { x.OrderId, x.SeatId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ActorId, x.RequestKey }).IsUnique();
        b.HasIndex(x => new { x.CompletedAt, x.RetryAt });
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false);
        b.Property(x => x.RefundAmount).HasPrecision(12, 3);
        b.Property(x => x.PaymentReference).HasMaxLength(120).IsUnicode(false);
        b.Property(x => x.RefundReference).HasMaxLength(120).IsUnicode(false);
    }
}
