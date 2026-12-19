using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Audit.Infrastructure.Projections;

internal sealed class AuditProjectionRepository(AuditDbContext context) : IAuditProjectionRepository
{
    public Task<AuditEntry?> GetAuditEntryByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return context.AuditEntries.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
    }

    public Task<EntityTimeline?> GetEntityTimelineAsync(
        string entityType,
        string entityId,
        CancellationToken cancellationToken = default)
    {
        return context.EntityTimelines.SingleOrDefaultAsync(
            t => t.EntityType == entityType && t.EntityId == entityId,
            cancellationToken);
    }

    public void InsertAuditEntry(AuditEntry auditEntry)
    {
        context.AuditEntries.Add(auditEntry);
    }

    public void InsertEntityTimeline(EntityTimeline entityTimeline)
    {
        context.EntityTimelines.Add(entityTimeline);
    }

    public async Task ClearAllProjectionsAsync(CancellationToken cancellationToken = default)
    {
        await context.AuditEntries.ExecuteDeleteAsync(cancellationToken);
        await context.EntityTimelines.ExecuteDeleteAsync(cancellationToken);
    }
}
