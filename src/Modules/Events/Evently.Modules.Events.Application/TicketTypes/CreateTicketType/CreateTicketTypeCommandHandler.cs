using Evently.Common.Application.Caching;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Events.Application.Abstractions.Caching;
using Evently.Modules.Events.Application.Abstractions.Data;
using Evently.Modules.Events.Domain.Events;
using Evently.Modules.Events.Domain.TicketTypes;

namespace Evently.Modules.Events.Application.TicketTypes.CreateTicketType;

internal sealed class CreateTicketTypeCommandHandler(
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    IUnitOfWork unitOfWork,
    ICacheService cacheService)
    : ICommandHandler<CreateTicketTypeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTicketTypeCommand request, CancellationToken cancellationToken)
    {
        Event? @event = await eventRepository.GetAsync(request.EventId, cancellationToken);

        if (@event is null)
        {
            return Result.Failure<Guid>(EventErrors.NotFound(request.EventId));
        }

        Result<TicketType> ticketType = TicketType.Create(@event, request.Name, request.Price, request.Currency, request.Quantity);

        if (ticketType.IsFailure)
        {
            return Result.Failure<Guid>(ticketType.Error);
        }

        ticketTypeRepository.Insert(ticketType.Value);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await cacheService.RemoveAsync(EventsCacheKeys.Event(@event.Id), cancellationToken);

        return ticketType.Value.Id;
    }
}
