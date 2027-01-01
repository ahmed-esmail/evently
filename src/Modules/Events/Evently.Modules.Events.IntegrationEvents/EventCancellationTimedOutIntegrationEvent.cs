using Evently.Common.Application.EventBus;

namespace Evently.Modules.Events.IntegrationEvents;

public sealed class EventCancellationTimedOutIntegrationEvent : IntegrationEvent
{
    public EventCancellationTimedOutIntegrationEvent(
        Guid id,
        DateTime occurredOnUtc,
        Guid eventId)
        : base(id, occurredOnUtc)
    {
        EventId = eventId;
    }

    public Guid EventId { get; init; }
}
