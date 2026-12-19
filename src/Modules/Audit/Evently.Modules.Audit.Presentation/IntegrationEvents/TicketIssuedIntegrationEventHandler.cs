using Evently.Common.Application.EventBus;
using Evently.Modules.Ticketing.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class TicketIssuedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<TicketIssuedIntegrationEvent>
{
    public override Task Handle(
        TicketIssuedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Ticketing",
            eventType: "TicketIssued",
            entityType: "Ticket",
            entityId: integrationEvent.TicketId.ToString("D"),
            actorId: integrationEvent.CustomerId.ToString("D"),
            cancellationToken);
    }
}
