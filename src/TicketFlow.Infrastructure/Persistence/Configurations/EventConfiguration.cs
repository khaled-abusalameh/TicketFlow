using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("Events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(x => x.Value, x => new EventId(x)).ValueGeneratedNever();
        builder.Property(x => x.OrganizerId).HasConversion(x => x.Value, x => new CustomerId(x));
        builder.Property(x => x.Slug).HasMaxLength(120).IsUnicode(false);
        builder.Property(x => x.Title).HasMaxLength(160);
        builder.Property(x => x.Venue).HasMaxLength(160);
        builder.Property(x => x.Status).HasConversion<byte>();
        builder.Property<byte[]>("RowVersion").IsRowVersion();
        builder.HasQueryFilter(x => !x.IsDeleted);
        builder.HasIndex(x => x.Slug).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.StartsAt, x.Id });
    }
}
