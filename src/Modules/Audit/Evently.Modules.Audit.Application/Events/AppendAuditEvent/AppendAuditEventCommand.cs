using Evently.Common.Application.Messaging;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Application.Events.AppendAuditEvent;

public sealed record AppendAuditEventCommand(
    string StreamId,
    string EventType,
    string EntityType,
    string EntityId,
    string SourceModule,
    string Payload,
    string? Metadata = null,
    string? ActorId = null,
    DateTime? OccurredOnUtc = null,
    long ExpectedVersion = ExpectedVersion.Any,
    Guid? EventId = null) : ICommand<AppendAuditEventResponse>;
