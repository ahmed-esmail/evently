using Evently.Common.Application.EventBus;
using Evently.Common.Application.Messaging;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.IntegrationEvents;

namespace Evently.Modules.Audit.Application.Events.AppendAuditEvent;

internal sealed class AuditEventAppendedDomainEventHandler(
    IAuditProjectionRepository projectionRepository,
    IUnitOfWork unitOfWork,
    IEventBus eventBus) : DomainEventHandler<AuditEventAppendedDomainEvent>
{
    public override async Task Handle(
        AuditEventAppendedDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        AuditEntry? existingEntry = await projectionRepository.GetAuditEntryByIdAsync(
            domainEvent.StoredEventId,
            cancellationToken);

        if (existingEntry is null)
        {
            var entry = AuditEntry.Create(
                domainEvent.StoredEventId,
                domainEvent.StreamId,
                domainEvent.Version,
                domainEvent.EventType,
                domainEvent.EntityType,
                domainEvent.EntityId,
                domainEvent.SourceModule,
                domainEvent.Payload,
                domainEvent.Metadata,
                domainEvent.ActorId,
                domainEvent.EventOccurredOnUtc,
                domainEvent.RecordedOnUtc);

            projectionRepository.InsertAuditEntry(entry);

            EntityTimeline? timeline = await projectionRepository.GetEntityTimelineAsync(
                domainEvent.EntityType,
                domainEvent.EntityId,
                cancellationToken);

            if (timeline is null)
            {
                var createdTimeline = EntityTimeline.Create(
                    domainEvent.EntityType,
                    domainEvent.EntityId,
                    domainEvent.StreamId,
                    domainEvent.Version,
                    domainEvent.EventType,
                    domainEvent.SourceModule,
                    domainEvent.ActorId,
                    domainEvent.EventOccurredOnUtc);

                projectionRepository.InsertEntityTimeline(createdTimeline);
            }
            else
            {
                timeline.ApplyEvent(
                    domainEvent.Version,
                    domainEvent.EventType,
                    domainEvent.SourceModule,
                    domainEvent.ActorId,
                    domainEvent.EventOccurredOnUtc);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await eventBus.PublishAsync(
            new AuditEventRecordedIntegrationEvent(
                domainEvent.Id,
                domainEvent.OccurredOnUtc,
                domainEvent.StoredEventId,
                domainEvent.StreamId,
                domainEvent.Version,
                domainEvent.EventType,
                domainEvent.EntityType,
                domainEvent.EntityId,
                domainEvent.SourceModule,
                domainEvent.ActorId,
                domainEvent.EventOccurredOnUtc),
            cancellationToken);
    }
}
