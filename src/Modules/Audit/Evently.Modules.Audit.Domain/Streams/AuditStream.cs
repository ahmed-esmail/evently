using Evently.Common.Domain;

namespace Evently.Modules.Audit.Domain.Streams;

public sealed class AuditStream
{
    private readonly List<StoredEvent> _events = [];
    private readonly List<StoredEvent> _uncommittedEvents = [];

    private AuditStream(string streamId)
    {
        StreamId = streamId;
    }

    public string StreamId { get; }

    public long CurrentVersion { get; private set; }

    public string? EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public DateTime? CreatedOnUtc { get; private set; }

    public DateTime? LastUpdatedOnUtc { get; private set; }

    public IReadOnlyList<StoredEvent> Events => _events.AsReadOnly();

    public IReadOnlyList<StoredEvent> UncommittedEvents => _uncommittedEvents.AsReadOnly();

    public static Result<AuditStream> Create(string streamId)
    {
        if (string.IsNullOrWhiteSpace(streamId))
        {
            return Result.Failure<AuditStream>(AuditErrors.InvalidStreamId);
        }

        return new AuditStream(streamId.Trim());
    }

    public static Result<AuditStream> Rehydrate(string streamId, IEnumerable<StoredEvent> storedEvents)
    {
        Result<AuditStream> streamResult = Create(streamId);
        if (streamResult.IsFailure)
        {
            return streamResult;
        }

        AuditStream stream = streamResult.Value;

        foreach (StoredEvent storedEvent in storedEvents.OrderBy(e => e.Version))
        {
            stream.Apply(storedEvent);
        }

        return stream;
    }

    public Result<StoredEvent> Append(
        Guid eventId,
        string eventType,
        string entityType,
        string entityId,
        string sourceModule,
        string payload,
        string? metadata,
        string? actorId,
        DateTime occurredOnUtc,
        DateTime recordedOnUtc,
        long expectedVersion = ExpectedVersion.Any)
    {
        if (expectedVersion < ExpectedVersion.Any)
        {
            return Result.Failure<StoredEvent>(AuditErrors.InvalidExpectedVersion(expectedVersion));
        }

        if (expectedVersion != ExpectedVersion.Any && expectedVersion != CurrentVersion)
        {
            return Result.Failure<StoredEvent>(
                AuditErrors.ConcurrencyConflict(StreamId, expectedVersion, CurrentVersion));
        }

        if (eventId != Guid.Empty && _events.Exists(e => e.Id == eventId))
        {
            return Result.Failure<StoredEvent>(AuditErrors.EventAlreadyExists(eventId));
        }

        long nextVersion = CurrentVersion + 1;

        Result<StoredEvent> storedEventResult = StoredEvent.Create(
            eventId,
            StreamId,
            nextVersion,
            eventType,
            entityType,
            entityId,
            sourceModule,
            payload,
            metadata,
            actorId,
            occurredOnUtc,
            recordedOnUtc);

        if (storedEventResult.IsFailure)
        {
            return storedEventResult;
        }

        StoredEvent storedEvent = storedEventResult.Value;

        Apply(storedEvent);
        _uncommittedEvents.Add(storedEvent);

        return storedEvent;
    }

    public void MarkEventsAsCommitted()
    {
        _uncommittedEvents.Clear();
    }

    private void Apply(StoredEvent storedEvent)
    {
        _events.Add(storedEvent);
        CurrentVersion = storedEvent.Version;
        EntityType ??= storedEvent.EntityType;
        EntityId ??= storedEvent.EntityId;
        CreatedOnUtc ??= storedEvent.OccurredOnUtc;
        LastUpdatedOnUtc = storedEvent.OccurredOnUtc;
    }
}
