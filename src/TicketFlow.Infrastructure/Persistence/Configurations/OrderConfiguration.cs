using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SeatCount).HasDefaultValue(1);
        builder.HasMany(x => x.Seats).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(x => x.Seats).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property(x => x.Id).HasConversion(x => x.Value, x => new OrderId(x)).ValueGeneratedNever();
        builder.Property(x => x.HoldId).HasConversion(x => x.Value, x => new HoldId(x));
        builder.Property(x => x.EventId).HasConversion(x => x.Value, x => new EventId(x));
        builder.Property(x => x.SeatId).HasConversion(x => x.Value, x => new SeatId(x));
        builder.Property(x => x.CustomerId).HasConversion(x => x.Value, x => new CustomerId(x));
        builder.Property(x => x.Status).HasConversion<byte>();
        builder.Property(x => x.PaymentReference).HasMaxLength(120).IsUnicode(false);
        builder.Property(x => x.RefundReference).HasMaxLength(120).IsUnicode(false);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
        builder.HasIndex(x => x.HoldId).IsUnique();
        // Original primary seat is historical after a partial refund; current ownership lives on Seats.
        builder.HasIndex(x => x.SeatId);
        builder.HasIndex(x => new { x.CustomerId, x.CreatedAt, x.Id });
        builder.HasOne<Hold>().WithMany().HasForeignKey(x => x.HoldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Seat>().WithMany().HasForeignKey(x => new { x.SeatId, x.EventId })
            .HasPrincipalKey(x => new { x.Id, x.EventId }).OnDelete(DeleteBehavior.Restrict);
        builder.OwnsOne(x => x.Total, money =>
        {
            money.Property(x => x.Amount).HasColumnName("TotalAmount").HasPrecision(12, 3);
            money.Property(x => x.Currency).HasColumnName("TotalCurrency").HasMaxLength(3).IsUnicode(false);
        });
        builder.Navigation(x => x.Total).IsRequired();
    }
}
