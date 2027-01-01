using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain.Payments;
using Microsoft.Extensions.Logging;

namespace Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;

internal sealed class ReconcilePaymentsCommandHandler(
    IPaymentReconciliationRepository reconciliationRepository,
    IPaymentService paymentService,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork,
    ILogger<ReconcilePaymentsCommandHandler> logger) : ICommandHandler<ReconcilePaymentsCommand, int>
{
    public async Task<Result<int>> Handle(
        ReconcilePaymentsCommand request,
        CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        int batchSize = Math.Clamp(request.BatchSize, 1, 500);
        IReadOnlyCollection<PaymentReconciliation> pending =
            await reconciliationRepository.GetPendingBatchWithLockAsync(batchSize, cancellationToken);

        if (pending.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(0);
        }

        int resolvedCount = 0;

        foreach (PaymentReconciliation record in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await paymentService.RefundAsync(new PaymentTransactionId(record.TransactionId), record.Amount);
                record.MarkRefunded(clock.UtcNow);
                resolvedCount++;
                TicketingMetrics.RecordPaymentAttempt("reconciled");
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(
                    exception,
                    "Failed to reconcile payment transaction {TransactionId} (reconciliation {ReconciliationId}).",
                    record.TransactionId,
                    record.Id);
                record.RecordAttemptFailure(exception.Message);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(resolvedCount);
    }
}
