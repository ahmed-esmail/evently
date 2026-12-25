using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Orders.CreateOrder;

internal sealed class CreateOrderCommandHandler(
    ICustomerRepository customerRepository,
    IOrderRepository orderRepository,
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    IPaymentRepository paymentRepository,
    IPaymentService paymentService,
    CartService cartService,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateOrderCommand>
{
    public async Task<Result> Handle(CreateOrderCommand request, CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Customer? customer = await customerRepository.GetAsync(request.CustomerId, cancellationToken);

        if (customer is null)
        {
            return Result.Failure(CustomerErrors.NotFound(request.CustomerId));
        }

        var order = Order.Create(customer, clock.UtcNow);

        Cart cart = await cartService.GetAsync(customer.Id, cancellationToken);

        if (!cart.Items.Any())
        {
            return Result.Failure(CartErrors.Empty);
        }

        Guid[] ticketTypeIds = cart.Items
            .Select(item => item.TicketTypeId)
            .Distinct()
            .ToArray();

        // Acquire shared locks on events in deterministic order to coordinate with CancelEventCommandHandler.
        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        Event? canceledEvent = events.FirstOrDefault(e => e.Canceled);

        if (canceledEvent is not null)
        {
            return Result.Failure(EventErrors.Canceled(canceledEvent.Id));
        }

        var eventsById = events.ToDictionary(e => e.Id);

        foreach (CartItem cartItem in cart.Items.OrderBy(item => item.TicketTypeId))
        {
            // This acquires a pessimistic lock in deterministic order to avoid deadlocks.
            TicketType? ticketType = await ticketTypeRepository.GetWithLockAsync(
                cartItem.TicketTypeId,
                cancellationToken);

            if (ticketType is null)
            {
                return Result.Failure(TicketTypeErrors.NotFound(cartItem.TicketTypeId));
            }

            if (!eventsById.TryGetValue(ticketType.EventId, out Event? @event))
            {
                return Result.Failure(EventErrors.NotFound(ticketType.EventId));
            }

            if (@event.Canceled)
            {
                return Result.Failure(EventErrors.Canceled(@event.Id));
            }

            Result<TicketQuantity> quantity = TicketQuantity.Create(cartItem.Quantity);
            if (quantity.IsFailure)
            {
                return Result.Failure(OrderErrors.InvalidQuantity);
            }

            Result addItem = order.AddItem(ticketType, quantity.Value);
            if (addItem.IsFailure)
            {
                return addItem;
            }

            Result reserve = ticketType.UpdateQuantity(quantity.Value);
            if (reserve.IsFailure)
            {
                return reserve;
            }
        }

        Result<Money> total = order.BeginPayment();
        if (total.IsFailure)
        {
            return Result.Failure(total.Error);
        }

        PaymentResponse response = await paymentService.ChargeAsync(total.Value);
        if (response.TransactionId.Value == Guid.Empty)
        {
            return Result.Failure(PaymentErrors.MissingTransaction);
        }

        Result paid = order.MarkAsPaid(response.Charged);
        if (paid.IsFailure)
        {
            return paid;
        }

        var payment = Payment.Create(order, response.TransactionId, response.Charged, clock.UtcNow);
        orderRepository.Insert(order);
        paymentRepository.Insert(payment);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        await cartService.ClearAsync(customer.Id, cancellationToken);

        return Result.Success();
    }
}
