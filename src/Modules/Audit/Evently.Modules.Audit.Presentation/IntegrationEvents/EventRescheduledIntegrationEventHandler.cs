using Evently.Common.Application.EventBus;
using Evently.Modules.Events.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class EventRescheduledIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<EventRescheduledIntegrationEvent>
{
    public override Task Handle(
        EventRescheduledIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Events",
            eventType: "EventRescheduled",
            entityType: "Event",
            entityId: integrationEvent.EventId.ToString("D"),
            actorId: null,
            cancellationToken);
    }
}
