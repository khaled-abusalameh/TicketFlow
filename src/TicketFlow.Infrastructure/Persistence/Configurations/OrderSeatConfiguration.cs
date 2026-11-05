using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class OrderSeatConfiguration : IEntityTypeConfiguration<OrderSeat>
{
    public void Configure(EntityTypeBuilder<OrderSeat> builder)
    {
        builder.ToTable("OrderSeats");
        builder.HasKey(x => new { x.OrderId, x.SeatId });
        builder.Property(x => x.OrderId).HasConversion(x => x.Value, x => new OrderId(x));
        builder.Property(x => x.SeatId).HasConversion(x => x.Value, x => new SeatId(x));
        builder.Property(x => x.HoldId).HasConversion(x => x.Value, x => new HoldId(x));
        builder.HasIndex(x => x.HoldId).IsUnique();
        builder.HasOne<Hold>().WithMany().HasForeignKey(x => x.HoldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Seat>().WithMany().HasForeignKey(x => x.SeatId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Label).HasMaxLength(20);
        builder.Property(x => x.Tier).HasMaxLength(60);
        builder.OwnsOne(x => x.Price, money =>
        {
            money.Property(x => x.Amount).HasColumnName("Amount").HasPrecision(12, 3);
            money.Property(x => x.Currency).HasColumnName("Currency").HasMaxLength(3).IsUnicode(false);
        });
        builder.Navigation(x => x.Price).IsRequired();
    }
}
