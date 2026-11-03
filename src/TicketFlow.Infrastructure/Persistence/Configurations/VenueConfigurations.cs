using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class VenueConfiguration : IEntityTypeConfiguration<VenueRecord>
{
    public void Configure(EntityTypeBuilder<VenueRecord> b)
    {
        b.ToTable("Venues"); b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100); b.Property(x => x.Address).HasMaxLength(300);
    }
}
internal sealed class HallConfiguration : IEntityTypeConfiguration<HallRecord>
{
    public void Configure(EntityTypeBuilder<HallRecord> b)
    {
        b.ToTable("Halls", table => table.HasCheckConstraint("CK_Halls_Layout", "[Rows] BETWEEN 1 AND 26 AND [Columns] BETWEEN 1 AND 40 AND [Revision] > 0"));
        b.HasKey(x => x.Id); b.Property(x => x.Name).HasMaxLength(50); b.Property(x => x.Tier).HasMaxLength(40);
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasIndex(x => new { x.VenueId, x.Name }).IsUnique();
        b.HasOne<VenueRecord>().WithMany().HasForeignKey(x => x.VenueId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class VenueMembershipConfiguration : IEntityTypeConfiguration<VenueMembership>
{
    public void Configure(EntityTypeBuilder<VenueMembership> b)
    {
        b.ToTable("VenueMemberships"); b.HasKey(x => new { x.VenueId, x.UserId });
        b.Property(x => x.Permission).HasMaxLength(20);
        b.HasOne<VenueRecord>().WithMany().HasForeignKey(x => x.VenueId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class HallBookingConfiguration : IEntityTypeConfiguration<HallBooking>
{
    public void Configure(EntityTypeBuilder<HallBooking> b)
    {
        b.ToTable("HallBookings", table => table.HasCheckConstraint("CK_HallBookings_Interval", "[EndsAt] > [StartsAt]"));
        b.HasKey(x => x.EventId); b.HasIndex(x => new { x.HallId, x.StartsAt, x.EndsAt });
        b.HasOne<HallRecord>().WithMany().HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class ManagementAuditConfiguration : IEntityTypeConfiguration<ManagementAuditRecord>
{
    public void Configure(EntityTypeBuilder<ManagementAuditRecord> b)
    {
        b.ToTable("ManagementAudit"); b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(60); b.Property(x => x.Target).HasMaxLength(200);
        b.HasIndex(x => x.At);
    }
}
