namespace Evently.Modules.Audit.Application.Entities.GetEntityAuditTrail;

public sealed record EntityAuditTrailResponse(
    string EntityType,
    string EntityId,
    string StreamId,
    long EventCount,
    long LatestVersion,
    string LastEventType,
    string LastSourceModule,
    string? LastActorId,
    DateTime FirstEventOnUtc,
    DateTime LastEventOnUtc,
    IReadOnlyList<AuditEntryResponse> Entries);

public sealed record AuditEntryResponse(
    Guid Id,
    string StreamId,
    long Version,
    string EventType,
    string EntityType,
    string EntityId,
    string SourceModule,
    string Summary,
    string Payload,
    string? Metadata,
    string? ActorId,
    DateTime OccurredOnUtc,
    DateTime RecordedOnUtc);
