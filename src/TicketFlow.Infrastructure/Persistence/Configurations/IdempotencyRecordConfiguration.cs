using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");
        builder.HasKey(x => new { x.CustomerId, x.Key, x.Operation });
        builder.Property(x => x.Operation).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Request).HasMaxLength(100).IsUnicode(false);
    }
}
