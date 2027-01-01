using System.Diagnostics;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Payments.RefundPaymentsForEvent;

internal sealed class RefundPaymentsForEventCommandHandler(
    IEventRepository eventRepository,
    IPaymentRepository paymentRepository,
    IOrderRepository orderRepository,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<RefundPaymentsForEventCommand>
{
    private const int OrderBatchSize = 100;

    public async Task<Result> Handle(RefundPaymentsForEventCommand request, CancellationToken cancellationToken)
    {
        long startedTimestamp = Stopwatch.GetTimestamp();
        Guid? afterOrderId = null;

        while (true)
        {
            await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

            Event? @event = await eventRepository.GetWithShareLockAsync(request.EventId, cancellationToken);

            if (@event is null)
            {
                return Result.Failure(EventErrors.NotFound(request.EventId));
            }

            IReadOnlyCollection<EventPayment> eventPayments =
                await paymentRepository.GetUnrefundedBatchForEventWithLockAsync(
                    @event,
                    OrderBatchSize,
                    afterOrderId,
                    cancellationToken);

            if (eventPayments.Count == 0)
            {
                @event.PaymentsRefunded();
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                TicketingMetrics.RecordRefundDuration(
                    "event_cancellation",
                    Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);

                return Result.Success();
            }

            Guid[] orderIds = eventPayments
                .Select(ep => ep.Payment.OrderId)
                .Distinct()
                .OrderBy(id => id)
                .ToArray();
            IReadOnlyDictionary<Guid, Order> orders = await orderRepository.GetByIdsWithLockAsync(orderIds, cancellationToken);
            DateTime utcNow = clock.UtcNow;

            foreach (IGrouping<Guid, EventPayment> orderPayments in eventPayments.GroupBy(ep => ep.Payment.OrderId))
            {
                if (!orders.TryGetValue(orderPayments.Key, out Order? order))
                {
                    return Result.Failure(OrderErrors.NotFound(orderPayments.Key));
                }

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

                decimal refunded = orderPayments.Sum(ep => ep.Payment.AmountRefunded ?? 0m);
                if (refunded > 0 && order.Status != OrderStatus.Refunded)
                {
                    Result result = order.RecordRefund(refunded);
                    if (result.IsFailure)
                    {
                        return result;
                    }
                }
            }

            afterOrderId = orderIds[^1];
            bool isFinalBatch = orderIds.Length < OrderBatchSize;
            if (isFinalBatch)
            {
                @event.PaymentsRefunded();
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (isFinalBatch)
            {
                TicketingMetrics.RecordRefundDuration(
                    "event_cancellation",
                    Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);

                return Result.Success();
            }
        }
    }
}
