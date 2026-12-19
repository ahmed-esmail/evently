using Evently.Common.Application.Clock;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Application.Events.AppendAuditEvent;

internal sealed class AppendAuditEventCommandHandler(
    IAuditEventStore auditEventStore,
    IDateTimeProvider dateTimeProvider,
    IUnitOfWork unitOfWork) : ICommandHandler<AppendAuditEventCommand, AppendAuditEventResponse>
{
    public async Task<Result<AppendAuditEventResponse>> Handle(
        AppendAuditEventCommand request,
        CancellationToken cancellationToken)
    {
        Guid eventId = request.EventId is { } providedId && providedId != Guid.Empty
            ? providedId
            : Guid.NewGuid();

        if (await auditEventStore.EventExistsAsync(eventId, cancellationToken))
        {
            return Result.Failure<AppendAuditEventResponse>(AuditErrors.EventAlreadyExists(eventId));
        }

        AuditStream stream = await auditEventStore.LoadStreamAsync(request.StreamId, cancellationToken);

        DateTime recordedOnUtc = dateTimeProvider.UtcNow;
        DateTime occurredOnUtc = request.OccurredOnUtc ?? recordedOnUtc;

        Result<StoredEvent> appendResult = stream.Append(
            eventId,
            request.EventType,
            request.EntityType,
            request.EntityId,
            request.SourceModule,
            request.Payload,
            request.Metadata,
            request.ActorId,
            occurredOnUtc,
            recordedOnUtc,
            request.ExpectedVersion);

        if (appendResult.IsFailure)
        {
            return Result.Failure<AppendAuditEventResponse>(appendResult.Error);
        }

        StoredEvent storedEvent = appendResult.Value;

        auditEventStore.Append(storedEvent);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        stream.MarkEventsAsCommitted();

        return new AppendAuditEventResponse(
            storedEvent.Id,
            storedEvent.StreamId,
            storedEvent.Version,
            storedEvent.RecordedOnUtc);
    }
}
