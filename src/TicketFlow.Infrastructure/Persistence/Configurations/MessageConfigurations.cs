using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketFlow.Infrastructure.Messaging;

namespace TicketFlow.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("Outbox");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Kind).HasMaxLength(80).IsUnicode(false);
        builder.Property(x => x.Payload).HasColumnType("nvarchar(max)");
        builder.Property(x => x.TraceParent).HasMaxLength(128).IsUnicode(false);
        builder.HasIndex(x => new { x.NextAttemptAt, x.OccurredAt }).HasFilter("[PublishedAt] IS NULL");
    }
}

internal sealed class InboxReceiptConfiguration : IEntityTypeConfiguration<InboxReceipt>
{
    public void Configure(EntityTypeBuilder<InboxReceipt> builder)
    {
        builder.ToTable("Inbox");
        builder.HasKey(x => new { x.Consumer, x.MessageId });
        builder.Property(x => x.Consumer).HasMaxLength(40).IsUnicode(false);
    }
}

internal sealed class TicketDocumentConfiguration : IEntityTypeConfiguration<TicketDocument>
{
    public void Configure(EntityTypeBuilder<TicketDocument> builder)
    {
        builder.ToTable("Tickets");
        builder.HasKey(x => x.OrderId);
        builder.Property(x => x.OrderId).ValueGeneratedNever();
        builder.Property(x => x.Pdf).HasColumnType("varbinary(max)");
        builder.HasIndex(x => new { x.CustomerId, x.CreatedAt });
    }
}

internal sealed class CustomerNotificationConfiguration : IEntityTypeConfiguration<CustomerNotification>
{
    public void Configure(EntityTypeBuilder<CustomerNotification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(x => x.OrderId);
        builder.Property(x => x.OrderId).ValueGeneratedNever();
        builder.Property(x => x.Message).HasMaxLength(240);
        builder.HasIndex(x => new { x.CustomerId, x.CreatedAt });
    }
}

internal sealed class RevenueFactConfiguration : IEntityTypeConfiguration<RevenueFact>
{
    public void Configure(EntityTypeBuilder<RevenueFact> builder)
    {
        builder.ToTable("RevenueFacts");
        builder.HasKey(x => x.OrderId);
        builder.Property(x => x.OrderId).ValueGeneratedNever();
        builder.Property(x => x.Amount).HasPrecision(12, 3);
        builder.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false);
        builder.HasIndex(x => new { x.EventId, x.Currency, x.PaidAt });
    }
}
