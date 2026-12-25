using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;

namespace Evently.Modules.Ticketing.Application.Carts.AddItemToCart;

internal sealed class AddItemToCartCommandHandler(
    ICustomerRepository customerRepository,
    ITicketTypeRepository ticketTypeRepository,
    IEventRepository eventRepository,
    CartService cartService)
    : ICommandHandler<AddItemToCartCommand>
{
    public async Task<Result> Handle(AddItemToCartCommand request, CancellationToken cancellationToken)
    {
        Customer? customer = await customerRepository.GetAsync(request.CustomerId, cancellationToken);

        if (customer is null)
        {
            return Result.Failure(CustomerErrors.NotFound(request.CustomerId));
        }

        TicketType? ticketType = await ticketTypeRepository.GetAsync(request.TicketTypeId, cancellationToken);

        if (ticketType is null)
        {
            return Result.Failure(TicketTypeErrors.NotFound(request.TicketTypeId));
        }

        Event? @event = await eventRepository.GetAsync(ticketType.EventId, cancellationToken);

        if (@event is null)
        {
            return Result.Failure(EventErrors.NotFound(ticketType.EventId));
        }

        if (@event.Canceled)
        {
            return Result.Failure(EventErrors.Canceled(@event.Id));
        }

        Result<TicketQuantity> quantity = TicketQuantity.Create(request.Quantity);
        if (quantity.IsFailure)
        {
            return Result.Failure(quantity.Error);
        }

        Cart cart = await cartService.GetAsync(request.CustomerId, cancellationToken);
        decimal existingQuantity = cart.Items
            .Where(item => item.TicketTypeId == request.TicketTypeId)
            .Sum(item => item.Quantity);

        if (ticketType.AvailableQuantity < existingQuantity + quantity.Value.Count)
        {
            return Result.Failure(TicketTypeErrors.NotEnoughQuantity(ticketType.AvailableQuantity));
        }

        var cartItem = new CartItem
        {
            TicketTypeId = request.TicketTypeId,
            Quantity = quantity.Value.Count,
            Price = ticketType.Price,
            Currency = ticketType.Currency
        };

        await cartService.AddItemAsync(request.CustomerId, cartItem, cancellationToken);

        return Result.Success();
    }
}
