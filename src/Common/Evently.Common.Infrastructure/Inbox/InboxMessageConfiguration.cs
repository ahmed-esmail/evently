using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Common.Infrastructure.Inbox;

public sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.Content).HasMaxLength(2000).HasColumnType("jsonb");

        builder.HasIndex(o => new { o.NextRetryAtUtc, o.OccurredOnUtc })
            .HasFilter("processed_on_utc IS NULL");

        builder.HasIndex(o => o.ProcessedOnUtc)
            .HasFilter("error IS NOT NULL");
    }
}
