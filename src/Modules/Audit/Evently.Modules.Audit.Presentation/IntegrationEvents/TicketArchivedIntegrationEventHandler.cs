using Evently.Common.Application.EventBus;
using Evently.Modules.Ticketing.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class TicketArchivedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<TicketArchivedIntegrationEvent>
{
    public override Task Handle(
        TicketArchivedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Ticketing",
            eventType: "TicketArchived",
            entityType: "Ticket",
            entityId: integrationEvent.TicketId.ToString("D"),
            actorId: null,
            cancellationToken);
    }
}
