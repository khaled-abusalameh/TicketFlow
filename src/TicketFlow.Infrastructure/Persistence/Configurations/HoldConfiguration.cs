using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class HoldConfiguration : IEntityTypeConfiguration<Hold>
{
    public void Configure(EntityTypeBuilder<Hold> builder)
    {
        builder.ToTable("Holds");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(x => x.Value, x => new HoldId(x)).ValueGeneratedNever();
        builder.Property(x => x.EventId).HasConversion(x => x.Value, x => new EventId(x));
        builder.Property(x => x.SeatId).HasConversion(x => x.Value, x => new SeatId(x));
        builder.Property(x => x.CustomerId).HasConversion(x => x.Value, x => new CustomerId(x));
        builder.Property(x => x.Status).HasConversion<byte>();
        builder.Property<byte[]>("RowVersion").IsRowVersion();
        builder.HasIndex(x => new { x.Status, x.ExpiresAt });
        builder.HasOne<Seat>().WithMany().HasForeignKey(x => new { x.SeatId, x.EventId })
            .HasPrincipalKey(x => new { x.Id, x.EventId }).OnDelete(DeleteBehavior.Restrict);
    }
}
