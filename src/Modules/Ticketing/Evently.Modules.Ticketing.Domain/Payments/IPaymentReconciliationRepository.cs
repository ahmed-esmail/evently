namespace Evently.Modules.Ticketing.Domain.Payments;

public interface IPaymentReconciliationRepository
{
    Task<PaymentReconciliation?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PaymentReconciliation>> GetPendingBatchWithLockAsync(
        int batchSize,
        CancellationToken cancellationToken = default);

    void Insert(PaymentReconciliation reconciliation);
}
