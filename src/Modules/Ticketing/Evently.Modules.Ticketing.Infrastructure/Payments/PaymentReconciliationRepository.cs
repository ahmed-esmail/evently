using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentReconciliationRepository(TicketingDbContext context)
    : IPaymentReconciliationRepository
{
    public async Task<PaymentReconciliation?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.PaymentReconciliations
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyCollection<PaymentReconciliation>> GetPendingBatchWithLockAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        int pendingStatus = (int)PaymentReconciliationStatus.PendingRefund;

        List<PaymentReconciliation> rows = await context.PaymentReconciliations
            .FromSql(
                $"""
                SELECT id, reservation_id, customer_id, transaction_id, amount, currency,
                       reason, status, attempt_count, last_error, created_at_utc, resolved_at_utc
                FROM ticketing.payment_reconciliations
                WHERE status = {pendingStatus}
                ORDER BY created_at_utc, id
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return rows.Select(r => context.TrackLocked(r, r.Id)).ToList();
    }

    public void Insert(PaymentReconciliation reconciliation)
    {
        context.PaymentReconciliations.Add(reconciliation);
    }
}
