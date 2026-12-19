using Evently.Modules.Audit.Domain.Streams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Audit.Infrastructure.Streams;

internal sealed class StoredEventConfiguration : IEntityTypeConfiguration<StoredEvent>
{
    public void Configure(EntityTypeBuilder<StoredEvent> builder)
    {
        builder.ToTable("stored_events");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.StreamId)
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(e => e.Version)
            .IsRequired();

        builder.Property(e => e.EventType)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.EntityType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(e => e.EntityId)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.SourceModule)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(e => e.Payload)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(e => e.Metadata)
            .HasColumnType("jsonb");

        builder.Property(e => e.ActorId)
            .HasMaxLength(200);

        builder.Property(e => e.OccurredOnUtc)
            .IsRequired();

        builder.Property(e => e.RecordedOnUtc)
            .IsRequired();

        builder.HasIndex(e => new { e.StreamId, e.Version })
            .IsUnique()
            .HasDatabaseName("ix_stored_events_stream_id_version");

        builder.HasIndex(e => new { e.EntityType, e.EntityId, e.Version })
            .HasDatabaseName("ix_stored_events_entity_type_entity_id_version");

        builder.HasIndex(e => e.OccurredOnUtc)
            .HasDatabaseName("ix_stored_events_occurred_on_utc");

        builder.HasIndex(e => e.SourceModule)
            .HasDatabaseName("ix_stored_events_source_module");
    }
}
