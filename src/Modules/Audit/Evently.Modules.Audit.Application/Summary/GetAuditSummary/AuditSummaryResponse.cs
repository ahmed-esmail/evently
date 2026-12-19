namespace Evently.Modules.Audit.Application.Summary.GetAuditSummary;

public sealed record AuditSummaryResponse(
    long TotalEvents,
    long TotalStreams,
    long TotalEntities,
    DateTime? LastEventOccurredOnUtc,
    IReadOnlyList<ModuleEventCountResponse> EventsByModule,
    IReadOnlyList<EventTypeCountResponse> EventsByType);

public sealed record ModuleEventCountResponse(string SourceModule, long EventCount);

public sealed record EventTypeCountResponse(string EventType, long EventCount);
