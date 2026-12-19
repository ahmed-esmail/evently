using Evently.Common.Application.EventBus;
using Evently.Modules.Users.IntegrationEvents;
using MediatR;

namespace Evently.Modules.Audit.Presentation.IntegrationEvents;

internal sealed class UserProfileUpdatedIntegrationEventHandler(ISender sender)
    : IntegrationEventHandler<UserProfileUpdatedIntegrationEvent>
{
    public override Task Handle(
        UserProfileUpdatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        string userId = integrationEvent.UserId.ToString("D");

        return AuditIntegrationEventRecorder.RecordAsync(
            sender,
            integrationEvent,
            sourceModule: "Users",
            eventType: "UserProfileUpdated",
            entityType: "User",
            entityId: userId,
            actorId: userId,
            cancellationToken);
    }
}
