using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Tickets;

namespace Evently.Modules.Ticketing.Application.Tickets.ArchiveTicketsForEvent;

internal sealed class ArchiveTicketsForEventCommandHandler(
    IEventRepository eventRepository,
    ITicketRepository ticketRepository,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ArchiveTicketsForEventCommand>
{
    private const int BatchSize = 500;

    public async Task<Result> Handle(ArchiveTicketsForEventCommand request, CancellationToken cancellationToken)
    {
        while (true)
        {
            await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

            Event? @event = await eventRepository.GetWithLockAsync(request.EventId, cancellationToken);

            if (@event is null)
            {
                return Result.Failure(EventErrors.NotFound(request.EventId));
            }

            IReadOnlyCollection<Ticket> batch = await ticketRepository.GetUnarchivedBatchForEventAsync(
                @event,
                BatchSize,
                cancellationToken);

            foreach (Ticket ticket in batch)
            {
                ticket.Archive();
            }

            bool isFinalBatch = batch.Count < BatchSize;
            if (isFinalBatch)
            {
                @event.TicketsArchived();
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (isFinalBatch)
            {
                return Result.Success();
            }
        }
    }
}
