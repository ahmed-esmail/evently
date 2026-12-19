using System.Globalization;
using Evently.Common.Domain;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Domain.Projections;

public sealed class AuditEntry : Entity
{
    private AuditEntry()
    {
    }

    public Guid Id { get; private set; }

    public string StreamId { get; private set; }

    public long Version { get; private set; }

    public string EventType { get; private set; }

    public string EntityType { get; private set; }

    public string EntityId { get; private set; }

    public string SourceModule { get; private set; }

    public string Summary { get; private set; }

    public string Payload { get; private set; }

    public string? Metadata { get; private set; }

    public string? ActorId { get; private set; }

    public DateTime OccurredOnUtc { get; private set; }

    public DateTime RecordedOnUtc { get; private set; }

    public static AuditEntry FromStoredEvent(StoredEvent storedEvent)
    {
        return Create(
            storedEvent.Id,
            storedEvent.StreamId,
            storedEvent.Version,
            storedEvent.EventType,
            storedEvent.EntityType,
            storedEvent.EntityId,
            storedEvent.SourceModule,
            storedEvent.Payload,
            storedEvent.Metadata,
            storedEvent.ActorId,
            storedEvent.OccurredOnUtc,
            storedEvent.RecordedOnUtc);
    }

    public static AuditEntry Create(
        Guid id,
        string streamId,
        long version,
        string eventType,
        string entityType,
        string entityId,
        string sourceModule,
        string payload,
        string? metadata,
        string? actorId,
        DateTime occurredOnUtc,
        DateTime recordedOnUtc)
    {
        string summary = BuildSummary(sourceModule, eventType, entityType, entityId, version);

        return new AuditEntry
        {
            Id = id,
            StreamId = streamId,
            Version = version,
            EventType = eventType,
            EntityType = entityType,
            EntityId = entityId,
            SourceModule = sourceModule,
            Summary = summary,
            Payload = payload,
            Metadata = metadata,
            ActorId = actorId,
            OccurredOnUtc = occurredOnUtc,
            RecordedOnUtc = recordedOnUtc
        };
    }

    private static string BuildSummary(
        string sourceModule,
        string eventType,
        string entityType,
        string entityId,
        long version)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{sourceModule}] {eventType} on {entityType}:{entityId} (v{version})");
    }
}
