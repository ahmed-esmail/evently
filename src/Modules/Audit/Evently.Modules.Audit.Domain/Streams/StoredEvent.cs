using Evently.Common.Domain;

namespace Evently.Modules.Audit.Domain.Streams;

public sealed class StoredEvent : Entity
{
    private StoredEvent()
    {
    }

    public Guid Id { get; private set; }

    public string StreamId { get; private set; }

    public long Version { get; private set; }

    public string EventType { get; private set; }

    public string EntityType { get; private set; }

    public string EntityId { get; private set; }

    public string SourceModule { get; private set; }

    public string Payload { get; private set; }

    public string? Metadata { get; private set; }

    public string? ActorId { get; private set; }

    public DateTime OccurredOnUtc { get; private set; }

    public DateTime RecordedOnUtc { get; private set; }

    public static Result<StoredEvent> Create(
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
        if (string.IsNullOrWhiteSpace(streamId))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidStreamId);
        }

        if (version <= 0)
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidVersion);
        }

        if (string.IsNullOrWhiteSpace(eventType))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidEventType);
        }

        if (string.IsNullOrWhiteSpace(entityType))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidEntityType);
        }

        if (string.IsNullOrWhiteSpace(entityId))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidEntityId);
        }

        if (string.IsNullOrWhiteSpace(sourceModule))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidSourceModule);
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidPayload);
        }

        var storedEvent = new StoredEvent
        {
            Id = id == Guid.Empty ? Guid.NewGuid() : id,
            StreamId = streamId.Trim(),
            Version = version,
            EventType = eventType.Trim(),
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            SourceModule = sourceModule.Trim(),
            Payload = payload,
            Metadata = metadata,
            ActorId = string.IsNullOrWhiteSpace(actorId) ? null : actorId.Trim(),
            OccurredOnUtc = occurredOnUtc,
            RecordedOnUtc = recordedOnUtc
        };

        storedEvent.Raise(new AuditEventAppendedDomainEvent(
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
            storedEvent.RecordedOnUtc));

        return storedEvent;
    }
}
