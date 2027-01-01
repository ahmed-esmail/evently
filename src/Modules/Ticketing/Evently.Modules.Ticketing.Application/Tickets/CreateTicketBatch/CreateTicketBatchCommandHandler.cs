using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Tickets;

namespace Evently.Modules.Ticketing.Application.Tickets.CreateTicketBatch;

internal sealed class CreateTicketBatchCommandHandler(
    IOrderRepository orderRepository,
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    ITicketRepository ticketRepository,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CreateTicketBatchCommand>
{
    public async Task<Result> Handle(CreateTicketBatchCommand request, CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Order? order = await orderRepository.GetWithLockAsync(request.OrderId, cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound(request.OrderId));
        }

        if (order.TicketsIssued)
        {
            return Result.Failure(OrderErrors.TicketsAlreadyIssued);
        }

        // A full refund can win the race with a delayed order-created message.
        if (order.Status == OrderStatus.Refunded)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }

        Guid[] ticketTypeIds = order.OrderItems
            .Select(item => item.TicketTypeId)
            .Distinct()
            .ToArray();

        // Acquire shared locks on involved events in deterministic order to coordinate with cancellation/archival.
        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        var eventsById = events.ToDictionary(e => e.Id);

        // Batch-fetch all required ticket types in a single query instead of querying per order item.
        IReadOnlyDictionary<Guid, TicketType> ticketTypesById = await ticketTypeRepository.GetByIdsAsync(
            ticketTypeIds,
            cancellationToken);

        Dictionary<Guid, TicketType> activeTicketTypes = [];
        foreach (OrderItem orderItem in order.OrderItems)
        {
            if (!ticketTypesById.TryGetValue(orderItem.TicketTypeId, out TicketType? ticketType))
            {
                return Result.Failure(TicketTypeErrors.NotFound(orderItem.TicketTypeId));
            }

            if (!eventsById.TryGetValue(ticketType.EventId, out Event? @event))
            {
                return Result.Failure(EventErrors.NotFound(ticketType.EventId));
            }

            if (!@event.Canceled)
            {
                activeTicketTypes[ticketType.Id] = ticketType;
            }
        }

        Result<IReadOnlyCollection<Ticket>> tickets = order.IssueTickets(activeTicketTypes, clock.UtcNow);
        if (tickets.IsFailure)
        {
            return Result.Failure(tickets.Error);
        }

        if (tickets.Value.Count > 0)
        {
            ticketRepository.InsertRange(tickets.Value);

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
