namespace Evently.Modules.Audit.Application.Events.AppendAuditEvent;

public sealed record AppendAuditEventResponse(
    Guid EventId,
    string StreamId,
    long Version,
    DateTime RecordedOnUtc);
