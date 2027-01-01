using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Reservations;
using Microsoft.Extensions.Options;

namespace Evently.Modules.Ticketing.Application.Reservations.CreateReservation;

internal sealed class CreateReservationCommandHandler(
    ICustomerRepository customerRepository,
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    ITicketReservationRepository reservationRepository,
    CartService cartService,
    IDateTimeProvider clock,
    IOptions<ReservationOptions> reservationOptions,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateReservationCommand, ReservationResponse>
{
    public async Task<Result<ReservationResponse>> Handle(
        CreateReservationCommand request,
        CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is { } key && key != Guid.Empty)
        {
            TicketReservation? existing = await reservationRepository.GetByIdempotencyKeyAsync(
                request.CustomerId,
                key,
                cancellationToken);

            if (existing is not null)
            {
                return MapResponse(existing);
            }
        }

        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Customer? customer = await customerRepository.GetAsync(request.CustomerId, cancellationToken);
        if (customer is null)
        {
            return Result.Failure<ReservationResponse>(CustomerErrors.NotFound(request.CustomerId));
        }

        Cart cart = await cartService.GetAsync(customer.Id, cancellationToken);
        if (cart.Items.Count == 0)
        {
            return Result.Failure<ReservationResponse>(CartErrors.Empty);
        }

        Guid[] ticketTypeIds = cart.Items
            .Select(item => item.TicketTypeId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        Event? canceledEvent = events.FirstOrDefault(e => e.Canceled);
        if (canceledEvent is not null)
        {
            return Result.Failure<ReservationResponse>(EventErrors.Canceled(canceledEvent.Id));
        }

        IReadOnlyDictionary<Guid, TicketType> ticketTypesById;
        try
        {
            ticketTypesById = await ticketTypeRepository.GetByIdsWithLockAsync(
                ticketTypeIds,
                failFastOnContention: true,
                cancellationToken);
        }
        catch (InventoryContestedException contested)
        {
            TicketingMetrics.RecordInventoryContention("lock_contention");
            return Result.Failure<ReservationResponse>(TicketTypeErrors.InventoryContested(contested.TicketTypeId));
        }

        var eventsById = events.ToDictionary(e => e.Id);
        int expirationMinutes = Math.Max(1, reservationOptions.Value.ExpirationMinutes);
        DateTime utcNow = clock.UtcNow;

        Result<TicketReservation> reservationResult = TicketReservation.Create(
            customer,
            utcNow,
            utcNow.AddMinutes(expirationMinutes),
            request.IdempotencyKey);

        if (reservationResult.IsFailure)
        {
            return Result.Failure<ReservationResponse>(reservationResult.Error);
        }

        TicketReservation reservation = reservationResult.Value;

        foreach (CartItem cartItem in cart.Items.OrderBy(item => item.TicketTypeId))
        {
            if (!ticketTypesById.TryGetValue(cartItem.TicketTypeId, out TicketType? ticketType))
            {
                return Result.Failure<ReservationResponse>(TicketTypeErrors.NotFound(cartItem.TicketTypeId));
            }

            if (!eventsById.TryGetValue(ticketType.EventId, out Event? @event))
            {
                return Result.Failure<ReservationResponse>(EventErrors.NotFound(ticketType.EventId));
            }

            if (@event.Canceled)
            {
                return Result.Failure<ReservationResponse>(EventErrors.Canceled(@event.Id));
            }

            Result<TicketQuantity> quantity = TicketQuantity.Create(cartItem.Quantity);
            if (quantity.IsFailure)
            {
                return Result.Failure<ReservationResponse>(OrderErrors.InvalidQuantity);
            }

            Result addItem = reservation.AddItem(ticketType, quantity.Value);
            if (addItem.IsFailure)
            {
                return Result.Failure<ReservationResponse>(addItem.Error);
            }

            Result reserve = ticketType.UpdateQuantity(quantity.Value);
            if (reserve.IsFailure)
            {
                TicketingMetrics.RecordInventoryContention("insufficient_stock");
                return Result.Failure<ReservationResponse>(reserve.Error);
            }
        }

        reservationRepository.Insert(reservation);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (request.ClearCart)
        {
            await cartService.ClearAsync(customer.Id, cancellationToken);
        }

        TicketingMetrics.RecordReservationCreated();

        return MapResponse(reservation);
    }

    internal static ReservationResponse MapResponse(TicketReservation reservation) =>
        new(
            reservation.Id,
            reservation.CustomerId,
            reservation.OrderId,
            reservation.Status,
            reservation.TotalPrice,
            reservation.Currency,
            reservation.CreatedAtUtc,
            reservation.ExpiresAtUtc,
            reservation.ConfirmedAtUtc,
            reservation.ReleasedAtUtc,
            reservation.FailureReason,
            reservation.Items
                .Select(i => new ReservationItemResponse(
                    i.Id,
                    i.EventId,
                    i.TicketTypeId,
                    i.Quantity,
                    i.UnitPrice,
                    i.Price,
                    i.Currency))
                .ToList());
}
