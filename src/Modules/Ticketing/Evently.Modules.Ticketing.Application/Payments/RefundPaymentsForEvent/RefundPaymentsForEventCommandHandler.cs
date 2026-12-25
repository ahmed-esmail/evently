using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Payments.RefundPaymentsForEvent;

internal sealed class RefundPaymentsForEventCommandHandler(
    IEventRepository eventRepository,
    IPaymentRepository paymentRepository,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<RefundPaymentsForEventCommand>
{
    public async Task<Result> Handle(RefundPaymentsForEventCommand request, CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Event? @event = await eventRepository.GetWithShareLockAsync(request.EventId, cancellationToken);

        if (@event is null)
        {
            return Result.Failure(EventErrors.NotFound(request.EventId));
        }

        IReadOnlyCollection<EventPayment> eventPayments = await paymentRepository.GetForEventWithLockAsync(
            @event,
            cancellationToken);

        DateTime utcNow = clock.UtcNow;

        foreach (IGrouping<Guid, EventPayment> orderPayments in eventPayments.GroupBy(ep => ep.Payment.OrderId))
        {
            decimal eventOrderAmount = orderPayments.First().EventOrderAmount;
            decimal alreadyRefundedForEvent = orderPayments.Sum(
                ep => ep.Payment.GetRefundedAmountForEvent(@event.Id));
            decimal remainingEventAmount = Math.Max(decimal.Zero, eventOrderAmount - alreadyRefundedForEvent);

            if (remainingEventAmount <= decimal.Zero)
            {
                continue;
            }

            foreach (EventPayment eventPayment in orderPayments)
            {
                if (remainingEventAmount <= decimal.Zero)
                {
                    break;
                }

                if (eventPayment.Payment.HasEventRefund(@event.Id))
                {
                    continue;
                }

                Result<decimal> refundResult = eventPayment.Payment.RefundForEvent(@event.Id, remainingEventAmount, utcNow);

                if (refundResult.IsFailure)
                {
                    return refundResult;
                }

                remainingEventAmount -= refundResult.Value;
            }
        }

        @event.PaymentsRefunded();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
