using System.Diagnostics;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;
using Evently.Modules.Ticketing.Application.Reservations.CreateReservation;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using MediatR;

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
    IUnitOfWork unitOfWork,
    ISender? sender = null) : ICommandHandler<CreateOrderCommand>
{
    public async Task<Result> Handle(CreateOrderCommand request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is { } key && key != Guid.Empty)
        {
            Order? existingOrder = await orderRepository.GetByIdempotencyKeyAsync(
                request.CustomerId,
                key,
                cancellationToken);

            if (existingOrder is not null)
            {
                return Result.Success();
            }
        }

        // In production DI, decouple external payment I/O from DB row locks via the reservation orchestration pipeline.
        if (sender is not null)
        {
            Result<ReservationResponse> reservationResult = await sender.Send(
                new CreateReservationCommand(request.CustomerId, request.IdempotencyKey, ClearCart: false),
                cancellationToken);

            if (reservationResult.IsFailure)
            {
                return Result.Failure(reservationResult.Error);
            }

            Result<Guid> confirmResult = await sender.Send(
                new ConfirmReservationCommand(reservationResult.Value.Id, request.CustomerId),
                cancellationToken);

            if (confirmResult.IsFailure)
            {
                return Result.Failure(confirmResult.Error);
            }

            await cartService.ClearAsync(request.CustomerId, cancellationToken);
            return Result.Success();
        }

        return await HandleDirectCheckoutAsync(request, cancellationToken);
    }

    private async Task<Result> HandleDirectCheckoutAsync(
        CreateOrderCommand request,
        CancellationToken cancellationToken)
    {
        long startedTimestamp = Stopwatch.GetTimestamp();

        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Customer? customer = await customerRepository.GetAsync(request.CustomerId, cancellationToken);

        if (customer is null)
        {
            return Result.Failure(CustomerErrors.NotFound(request.CustomerId));
        }

        var order = Order.Create(customer, clock.UtcNow, request.IdempotencyKey);

        Cart cart = await cartService.GetAsync(customer.Id, cancellationToken);

        if (cart.Items.Count == 0)
        {
            return Result.Failure(CartErrors.Empty);
        }

        Guid[] ticketTypeIds = cart.Items
            .Select(item => item.TicketTypeId)
            .Distinct()
            .ToArray();

        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        Event? canceledEvent = events.FirstOrDefault(e => e.Canceled);

        if (canceledEvent is not null)
        {
            TicketingMetrics.RecordCheckoutAttempt("canceled_event", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
            return Result.Failure(EventErrors.Canceled(canceledEvent.Id));
        }

        var eventsById = events.ToDictionary(e => e.Id);

        foreach (CartItem cartItem in cart.Items.OrderBy(item => item.TicketTypeId))
        {
            TicketType? ticketType;
            try
            {
                ticketType = await ticketTypeRepository.GetWithLockAsync(
                    cartItem.TicketTypeId,
                    cancellationToken);
            }
            catch (InventoryContestedException contested)
            {
                TicketingMetrics.RecordInventoryContention("lock_contention");
                TicketingMetrics.RecordCheckoutAttempt("contested", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
                return Result.Failure(TicketTypeErrors.InventoryContested(contested.TicketTypeId));
            }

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
                TicketingMetrics.RecordInventoryContention("insufficient_stock");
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
            TicketingMetrics.RecordPaymentAttempt("failed");
            return Result.Failure(PaymentErrors.MissingTransaction);
        }

        Result paid = order.MarkAsPaid(response.Charged);
        if (paid.IsFailure)
        {
            TicketingMetrics.RecordPaymentAttempt("failed");
            return paid;
        }

        TicketingMetrics.RecordPaymentAttempt("succeeded");

        var payment = Payment.Create(order, response.TransactionId, response.Charged, clock.UtcNow);
        orderRepository.Insert(order);
        paymentRepository.Insert(payment);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        await cartService.ClearAsync(customer.Id, cancellationToken);

        TicketingMetrics.RecordCheckoutAttempt("succeeded", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);

        return Result.Success();
    }
}
