using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Outbox;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.Infrastructure.Projections;
using Evently.Modules.Audit.Infrastructure.Streams;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Audit.Infrastructure.Database;

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options)
    : DbContext(options), IUnitOfWork
{
    internal DbSet<StoredEvent> StoredEvents { get; set; }

    internal DbSet<AuditEntry> AuditEntries { get; set; }

    internal DbSet<EntityTimeline> EntityTimelines { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schemas.Audit);

        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new StoredEventConfiguration());
        modelBuilder.ApplyConfiguration(new AuditEntryConfiguration());
        modelBuilder.ApplyConfiguration(new EntityTimelineConfiguration());
    }
}
