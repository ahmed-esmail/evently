using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Events;

namespace Evently.Modules.Ticketing.Application.Events.CreateEvent;

internal sealed class CreateEventCommandHandler(
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CreateEventCommand>
{
    public async Task<Result> Handle(CreateEventCommand request, CancellationToken cancellationToken)
    {
        var @event = Event.Create(
            request.EventId,
            request.Title,
            request.Description,
            request.Location,
            request.StartsAtUtc,
            request.EndsAtUtc);

        List<TicketType> ticketTypes = [];
        foreach (CreateEventCommand.TicketTypeRequest item in request.TicketTypes)
        {
            Result<TicketType> ticketType = TicketType.Create(
                item.TicketTypeId, item.EventId, item.Name, item.Price, item.Currency, item.Quantity);

            if (ticketType.IsFailure)
            {
                return Result.Failure(ticketType.Error);
            }

            ticketTypes.Add(ticketType.Value);
        }

        eventRepository.Insert(@event);
        ticketTypeRepository.InsertRange(ticketTypes);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
