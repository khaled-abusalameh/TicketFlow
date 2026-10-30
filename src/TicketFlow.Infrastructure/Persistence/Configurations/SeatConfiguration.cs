using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class SeatConfiguration : IEntityTypeConfiguration<Seat>
{
    public void Configure(EntityTypeBuilder<Seat> builder)
    {
        builder.ToTable("Seats");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(x => x.Value, x => new SeatId(x)).ValueGeneratedNever();
        builder.Property(x => x.EventId).HasConversion(x => x.Value, x => new EventId(x));
        builder.Property(x => x.ActiveHoldId).HasConversion(x => x!.Value.Value, x => new HoldId(x));
        builder.Property(x => x.SoldOrderId).HasConversion(x => x!.Value.Value, x => new OrderId(x));
        builder.Property(x => x.Label).HasMaxLength(20);
        builder.Property(x => x.Tier).HasMaxLength(60);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
        builder.HasAlternateKey(x => new { x.Id, x.EventId });
        builder.HasIndex(x => new { x.EventId, x.Label }).IsUnique();
        builder.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        // ActiveHoldId/SoldOrderId are fences. Avoid cyclic EF insert dependencies; Orders/Holds reference inventory.
        builder.OwnsOne(x => x.Price, money =>
        {
            money.Property(x => x.Amount).HasColumnName("PriceAmount").HasPrecision(12, 3);
            money.Property(x => x.Currency).HasColumnName("PriceCurrency").HasMaxLength(3).IsUnicode(false);
        });
        builder.Navigation(x => x.Price).IsRequired();
    }
}
