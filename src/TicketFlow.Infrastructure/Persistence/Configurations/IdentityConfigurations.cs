using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class UserRecordConfiguration : IEntityTypeConfiguration<UserRecord>
{
    public void Configure(EntityTypeBuilder<UserRecord> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.DisplayName).HasMaxLength(80);
        builder.Property(x => x.PasswordHash).HasMaxLength(512).IsUnicode(false);
        builder.Property(x => x.Role).HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(x => x.Email).IsUnique();
    }
}

internal sealed class RefreshFamilyConfiguration : IEntityTypeConfiguration<RefreshFamily>
{
    public void Configure(EntityTypeBuilder<RefreshFamily> builder)
    {
        builder.ToTable("RefreshFamilies");
        builder.HasKey(x => x.Id);
        builder.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ExpiresAt);
    }
}

internal sealed class RefreshCredentialConfiguration : IEntityTypeConfiguration<RefreshCredential>
{
    public void Configure(EntityTypeBuilder<RefreshCredential> builder)
    {
        builder.ToTable("RefreshCredentials");
        builder.HasKey(x => x.Hash);
        builder.Property(x => x.Hash).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.ReplacedByHash).HasMaxLength(64).IsUnicode(false);
        builder.HasOne<RefreshFamily>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
    }
}
