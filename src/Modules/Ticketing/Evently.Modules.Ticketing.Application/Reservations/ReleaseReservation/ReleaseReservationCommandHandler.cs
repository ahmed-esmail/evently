using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Reservations;

namespace Evently.Modules.Ticketing.Application.Reservations.ReleaseReservation;

internal sealed class ReleaseReservationCommandHandler(
    ITicketReservationRepository reservationRepository,
    ITicketTypeRepository ticketTypeRepository,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork) : ICommandHandler<ReleaseReservationCommand>
{
    public async Task<Result> Handle(ReleaseReservationCommand request, CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        TicketReservation? reservation = await reservationRepository.GetWithLockAsync(
            request.ReservationId,
            cancellationToken);

        if (reservation is null || reservation.CustomerId != request.CustomerId)
        {
            return Result.Failure(ReservationErrors.NotFound(request.ReservationId));
        }

        Result releaseResult = reservation.Release(clock.UtcNow);
        if (releaseResult.IsFailure)
        {
            return releaseResult;
        }

        Guid[] ticketTypeIds = reservation.Items
            .Select(i => i.TicketTypeId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        IReadOnlyDictionary<Guid, TicketType> ticketTypesById =
            await ticketTypeRepository.GetByIdsWithLockAsync(
                ticketTypeIds,
                failFastOnContention: false,
                cancellationToken);

        foreach (TicketReservationItem item in reservation.Items)
        {
            if (ticketTypesById.TryGetValue(item.TicketTypeId, out TicketType? ticketType))
            {
                Result<TicketQuantity> quantity = TicketQuantity.Create(item.Quantity);
                if (quantity.IsSuccess)
                {
                    ticketType.Release(quantity.Value);
                }
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        TicketingMetrics.RecordReservationReleased();

        return Result.Success();
    }
}
