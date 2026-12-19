using Evently.Common.Application.EventBus;
using Evently.Modules.Events.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class EventCanceledIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<EventCanceledIntegrationEvent>
{
    public override Task Handle(
        EventCanceledIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Events",
            eventType: "EventCanceled",
            entityType: "Event",
            entityId: integrationEvent.EventId.ToString("D"),
            actorId: null,
            cancellationToken);
    }
}
