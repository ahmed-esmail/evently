using System.Diagnostics;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Payments.RefundPayment;

internal sealed class RefundPaymentCommandHandler(
    IPaymentRepository paymentRepository,
    IOrderRepository orderRepository,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<RefundPaymentCommand>
{
    public async Task<Result> Handle(RefundPaymentCommand request, CancellationToken cancellationToken)
    {
        long startedTimestamp = Stopwatch.GetTimestamp();

        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Payment? payment = await paymentRepository.GetWithLockAsync(request.PaymentId, cancellationToken);

        if (payment is null)
        {
            return Result.Failure(PaymentErrors.NotFound(request.PaymentId));
        }

        IReadOnlyDictionary<Guid, Order> orders = await orderRepository.GetByIdsWithLockAsync(
            [payment.OrderId], cancellationToken);
        if (!orders.TryGetValue(payment.OrderId, out Order? order))
        {
            return Result.Failure(OrderErrors.NotFound(payment.OrderId));
        }

        Result result = payment.Refund(request.Amount, clock.UtcNow);

        if (result.IsFailure)
        {
            return Result.Failure(result.Error);
        }

        // Read sibling payments only after serializing refunds on this order.
        decimal otherRefunds = await paymentRepository.GetOtherRefundsAsync(payment, cancellationToken);
        Result refund = order.RecordRefund(otherRefunds + payment.AmountRefunded.GetValueOrDefault());
        if (refund.IsFailure)
        {
            return refund;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        TicketingMetrics.RecordRefundDuration("manual", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);

        return Result.Success();
    }
}
