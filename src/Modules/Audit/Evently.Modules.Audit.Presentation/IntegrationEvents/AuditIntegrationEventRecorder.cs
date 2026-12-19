using System.Text.Json;
using Evently.Common.Application.EventBus;
using Evently.Common.Application.Exceptions;
using Evently.Common.Domain;
using Evently.Modules.Audit.Application.Events.AppendAuditEvent;
using Evently.Modules.Audit.Domain.Streams;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal static class AuditIntegrationEventRecorder
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    internal static async Task RecordAsync<TIntegrationEvent>(
        ISender sender,
        TIntegrationEvent integrationEvent,
        string sourceModule,
        string eventType,
        string entityType,
        string entityId,
        string? actorId,
        CancellationToken cancellationToken)
        where TIntegrationEvent : IIntegrationEvent
    {
        string streamId = $"{entityType}:{entityId}";
        string payload = JsonSerializer.Serialize(integrationEvent, SerializerOptions);
        string metadata = JsonSerializer.Serialize(
            new
            {
                IntegrationEventId = integrationEvent.Id,
                EventClrType = typeof(TIntegrationEvent).Name
            },
            SerializerOptions);

        Result<AppendAuditEventResponse> result = await sender.Send(
            new AppendAuditEventCommand(
                streamId,
                eventType,
                entityType,
                entityId,
                sourceModule,
                payload,
                metadata,
                actorId,
                integrationEvent.OccurredOnUtc,
                ExpectedVersion.Any,
                integrationEvent.Id),
            cancellationToken);

        if (result.IsFailure &&
            !string.Equals(result.Error.Code, "Audit.EventAlreadyExists", StringComparison.Ordinal))
        {
            throw new EventlyException(nameof(AppendAuditEventCommand), result.Error);
        }
    }
}
