using Evently.Common.Application.EventBus;
using Evently.Modules.Events.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class EventCancellationCompletedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<EventCancellationCompletedIntegrationEvent>
{
    public override Task Handle(
        EventCancellationCompletedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Events",
            eventType: "EventCancellationCompleted",
            entityType: "Event",
            entityId: integrationEvent.EventId.ToString("D"),
            actorId: null,
            cancellationToken);
    }
}
