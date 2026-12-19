using Evently.Common.Domain;

namespace Evently.Modules.Audit.Domain.Streams;

public sealed class AuditEventAppendedDomainEvent(
    Guid storedEventId,
    string streamId,
    long version,
    string eventType,
    string entityType,
    string entityId,
    string sourceModule,
    string payload,
    string? metadata,
    string? actorId,
    DateTime eventOccurredOnUtc,
    DateTime recordedOnUtc) : DomainEvent
{
    public Guid StoredEventId { get; init; } = storedEventId;

    public string StreamId { get; init; } = streamId;

    public long Version { get; init; } = version;

    public string EventType { get; init; } = eventType;

    public string EntityType { get; init; } = entityType;

    public string EntityId { get; init; } = entityId;

    public string SourceModule { get; init; } = sourceModule;

    public string Payload { get; init; } = payload;

    public string? Metadata { get; init; } = metadata;

    public string? ActorId { get; init; } = actorId;

    public DateTime EventOccurredOnUtc { get; init; } = eventOccurredOnUtc;

    public DateTime RecordedOnUtc { get; init; } = recordedOnUtc;
}
