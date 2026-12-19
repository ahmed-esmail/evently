using Evently.Common.Application.EventBus;

namespace Evently.Modules.Audit.IntegrationEvents;

public sealed class AuditEventRecordedIntegrationEvent : IntegrationEvent
{
    public AuditEventRecordedIntegrationEvent(
        Guid id,
        DateTime occurredOnUtc,
        Guid auditEventId,
        string streamId,
        long version,
        string eventType,
        string entityType,
        string entityId,
        string sourceModule,
        string? actorId,
        DateTime eventOccurredOnUtc)
        : base(id, occurredOnUtc)
    {
        AuditEventId = auditEventId;
        StreamId = streamId;
        Version = version;
        EventType = eventType;
        EntityType = entityType;
        EntityId = entityId;
        SourceModule = sourceModule;
        ActorId = actorId;
        EventOccurredOnUtc = eventOccurredOnUtc;
    }

    public Guid AuditEventId { get; init; }

    public string StreamId { get; init; }

    public long Version { get; init; }

    public string EventType { get; init; }

    public string EntityType { get; init; }

    public string EntityId { get; init; }

    public string SourceModule { get; init; }

    public string? ActorId { get; init; }

    public DateTime EventOccurredOnUtc { get; init; }
}
