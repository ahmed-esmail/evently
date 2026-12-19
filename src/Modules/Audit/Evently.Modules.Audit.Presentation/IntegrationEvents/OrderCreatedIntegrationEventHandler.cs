using Evently.Common.Application.EventBus;
using Evently.Modules.Ticketing.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class OrderCreatedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<OrderCreatedIntegrationEvent>
{
    public override Task Handle(
        OrderCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Ticketing",
            eventType: "OrderCreated",
            entityType: "Order",
            entityId: integrationEvent.OrderId.ToString("D"),
            actorId: integrationEvent.CustomerId.ToString("D"),
            cancellationToken);
    }
}
