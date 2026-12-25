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
            return Result.Failure(OrderErrors.TicketsAlreadyIssues);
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

        List<Ticket> tickets = [];
        foreach (OrderItem orderItem in order.OrderItems)
        {
            TicketType? ticketType = await ticketTypeRepository.GetAsync(orderItem.TicketTypeId, cancellationToken);

            if (ticketType is null)
            {
                return Result.Failure(TicketTypeErrors.NotFound(orderItem.TicketTypeId));
            }

            if (!eventsById.TryGetValue(ticketType.EventId, out Event? @event))
            {
                return Result.Failure(EventErrors.NotFound(ticketType.EventId));
            }

            if (@event.Canceled)
            {
                continue;
            }

            int ticketCount = decimal.ToInt32(decimal.Truncate(orderItem.Quantity));

            for (int i = 0; i < ticketCount; i++)
            {
                var ticket = Ticket.Create(order, ticketType);

                tickets.Add(ticket);
            }
        }

        if (tickets.Count > 0)
        {
            Result result = order.IssueTickets();

            if (result.IsFailure)
            {
                return Result.Failure(result.Error);
            }

            ticketRepository.InsertRange(tickets);

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
