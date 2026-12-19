using Evently.Common.Application.EventBus;
using Evently.Modules.Users.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class UserRegisteredIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<UserRegisteredIntegrationEvent>
{
    public override Task Handle(
        UserRegisteredIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        string userId = integrationEvent.UserId.ToString("D");

        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Users",
            eventType: "UserRegistered",
            entityType: "User",
            entityId: userId,
            actorId: userId,
            cancellationToken);
    }
}
