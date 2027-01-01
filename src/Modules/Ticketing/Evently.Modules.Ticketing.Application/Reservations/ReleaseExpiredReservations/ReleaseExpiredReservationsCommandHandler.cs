using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Reservations;
using Microsoft.Extensions.Options;

namespace Evently.Modules.Ticketing.Application.Reservations.ReleaseExpiredReservations;

internal sealed class ReleaseExpiredReservationsCommandHandler(
    ITicketReservationRepository reservationRepository,
    ITicketTypeRepository ticketTypeRepository,
    IDateTimeProvider clock,
    IOptions<ReservationOptions> options,
    IUnitOfWork unitOfWork) : ICommandHandler<ReleaseExpiredReservationsCommand, int>
{
    public async Task<Result<int>> Handle(
        ReleaseExpiredReservationsCommand request,
        CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        DateTime utcNow = clock.UtcNow;
        int graceSeconds = Math.Max(0, options.Value.PaymentPendingGraceSeconds);
        DateTime paymentPendingCutoffUtc = utcNow.AddSeconds(-graceSeconds);
        int batchSize = Math.Clamp(request.BatchSize, 1, 1000);

        IReadOnlyCollection<TicketReservation> expiredReservations =
            await reservationRepository.GetExpiredBatchWithLockAsync(
                utcNow,
                paymentPendingCutoffUtc,
                batchSize,
                cancellationToken);

        if (expiredReservations.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(0);
        }

        Guid[] ticketTypeIds = expiredReservations
            .SelectMany(r => r.Items)
            .Select(i => i.TicketTypeId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        IReadOnlyDictionary<Guid, TicketType> ticketTypesById =
            await ticketTypeRepository.GetByIdsWithLockAsync(
                ticketTypeIds,
                failFastOnContention: false,
                cancellationToken);

        int releasedCount = 0;

        foreach (TicketReservation reservation in expiredReservations)
        {
            Result expire = reservation.Expire(utcNow);
            if (expire.IsFailure)
            {
                continue;
            }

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

            releasedCount++;
        }

        if (releasedCount > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            TicketingMetrics.RecordReservationExpired(releasedCount);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(releasedCount);
    }
}
