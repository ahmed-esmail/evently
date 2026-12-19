namespace Evently.Modules.Audit.Domain.Projections;

public interface IAuditProjectionRepository
{
    Task<AuditEntry?> GetAuditEntryByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<EntityTimeline?> GetEntityTimelineAsync(
        string entityType,
        string entityId,
        CancellationToken cancellationToken = default);

    void InsertAuditEntry(AuditEntry auditEntry);

    void InsertEntityTimeline(EntityTimeline entityTimeline);

    Task ClearAllProjectionsAsync(CancellationToken cancellationToken = default);
}
