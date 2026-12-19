using Evently.Modules.Audit.Domain.Projections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Audit.Infrastructure.Projections;

internal sealed class EntityTimelineConfiguration : IEntityTypeConfiguration<EntityTimeline>
{
    public void Configure(EntityTypeBuilder<EntityTimeline> builder)
    {
        builder.ToTable("entity_timelines");

        builder.HasKey(t => new { t.EntityType, t.EntityId });

        builder.Property(t => t.EntityType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(t => t.EntityId)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.StreamId)
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(t => t.EventCount)
            .IsRequired();

        builder.Property(t => t.LatestVersion)
            .IsRequired();

        builder.Property(t => t.LastEventType)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.LastSourceModule)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(t => t.LastActorId)
            .HasMaxLength(200);

        builder.Property(t => t.FirstEventOnUtc)
            .IsRequired();

        builder.Property(t => t.LastEventOnUtc)
            .IsRequired();

        builder.HasIndex(t => t.StreamId)
            .HasDatabaseName("ix_entity_timelines_stream_id");

        builder.HasIndex(t => t.LastEventOnUtc)
            .HasDatabaseName("ix_entity_timelines_last_event_on_utc");
    }
}
