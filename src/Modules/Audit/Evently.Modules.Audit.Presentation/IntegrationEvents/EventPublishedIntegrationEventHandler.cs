using Evently.Common.Application.EventBus;
using Evently.Modules.Events.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class EventPublishedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<EventPublishedIntegrationEvent>
{
    public override Task Handle(
        EventPublishedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Events",
            eventType: "EventPublished",
            entityType: "Event",
            entityId: integrationEvent.EventId.ToString("D"),
            actorId: null,
            cancellationToken);
    }
}
