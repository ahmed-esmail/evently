using Evently.Common.Domain;

namespace Evently.Modules.Events.Domain.Events;

public sealed class EventCanceledDomainEvent(Guid eventId, bool wasPublished = true) : DomainEvent
{
    public Guid EventId { get; init; } = eventId;

    public bool WasPublished { get; init; } = wasPublished;
}
