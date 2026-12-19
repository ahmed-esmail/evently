namespace Evently.Modules.Audit.Application.Streams.GetAuditStream;

public sealed record AuditStreamResponse(
    string StreamId,
    long CurrentVersion,
    int EventCount,
    IReadOnlyList<StoredEventResponse> Events);

public sealed record StoredEventResponse(
    Guid Id,
    string StreamId,
    long Version,
    string EventType,
    string EntityType,
    string EntityId,
    string SourceModule,
    string Payload,
    string? Metadata,
    string? ActorId,
    DateTime OccurredOnUtc,
    DateTime RecordedOnUtc);
