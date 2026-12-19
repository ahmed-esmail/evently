using Evently.Modules.Audit.Domain.Projections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Audit.Infrastructure.Projections;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");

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

        builder.Property(e => e.Summary)
            .HasMaxLength(500)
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
            .HasDatabaseName("ix_audit_entries_stream_id_version");

        builder.HasIndex(e => new { e.EntityType, e.EntityId, e.Version })
            .HasDatabaseName("ix_audit_entries_entity_type_entity_id_version");

        builder.HasIndex(e => e.SourceModule)
            .HasDatabaseName("ix_audit_entries_source_module");
    }
}
