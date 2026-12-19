using Evently.Common.Application.Clock;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Application.Projections.RebuildAuditProjections;

internal sealed class RebuildAuditProjectionsCommandHandler(
    IAuditEventStore auditEventStore,
    IAuditProjectionRepository projectionRepository,
    IDateTimeProvider dateTimeProvider,
    IUnitOfWork unitOfWork) : ICommandHandler<RebuildAuditProjectionsCommand, RebuildAuditProjectionsResponse>
{
    public async Task<Result<RebuildAuditProjectionsResponse>> Handle(
        RebuildAuditProjectionsCommand request,
        CancellationToken cancellationToken)
    {
        await projectionRepository.ClearAllProjectionsAsync(cancellationToken);

        IReadOnlyList<StoredEvent> storedEvents = await auditEventStore.ReadAllEventsAsync(cancellationToken);

        Dictionary<(string EntityType, string EntityId), EntityTimeline> timelines = [];

        foreach (StoredEvent storedEvent in storedEvents)
        {
            var entry = AuditEntry.FromStoredEvent(storedEvent);
            projectionRepository.InsertAuditEntry(entry);

            (string EntityType, string EntityId) key = (storedEvent.EntityType, storedEvent.EntityId);

            if (timelines.TryGetValue(key, out EntityTimeline? timeline))
            {
                timeline.ApplyEvent(
                    storedEvent.Version,
                    storedEvent.EventType,
                    storedEvent.SourceModule,
                    storedEvent.ActorId,
                    storedEvent.OccurredOnUtc);
            }
            else
            {
                var createdTimeline = EntityTimeline.Create(
                    storedEvent.EntityType,
                    storedEvent.EntityId,
                    storedEvent.StreamId,
                    storedEvent.Version,
                    storedEvent.EventType,
                    storedEvent.SourceModule,
                    storedEvent.ActorId,
                    storedEvent.OccurredOnUtc);

                timelines[key] = createdTimeline;
                projectionRepository.InsertEntityTimeline(createdTimeline);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RebuildAuditProjectionsResponse(
            storedEvents.Count,
            timelines.Count,
            dateTimeProvider.UtcNow);
    }
}
