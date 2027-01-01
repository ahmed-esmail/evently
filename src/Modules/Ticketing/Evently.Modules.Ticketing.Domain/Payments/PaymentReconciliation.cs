using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Payments;

public enum PaymentReconciliationStatus
{
    PendingRefund = 0,
    Refunded = 1,
    Failed = 2
}

public sealed class PaymentReconciliation : Entity
{
    private PaymentReconciliation()
    {
    }

    public Guid Id { get; private set; }

    public Guid ReservationId { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid TransactionId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public PaymentReconciliationStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    public string? LastError { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? ResolvedAtUtc { get; private set; }

    public static PaymentReconciliation Create(
        Guid reservationId,
        Guid customerId,
        PaymentTransactionId transactionId,
        Money amount,
        string reason,
        DateTime utcNow)
    {
        return new PaymentReconciliation
        {
            Id = Guid.NewGuid(),
            ReservationId = reservationId,
            CustomerId = customerId,
            TransactionId = transactionId.Value,
            Amount = amount.Amount,
            Currency = amount.Currency,
            Reason = string.IsNullOrWhiteSpace(reason) ? "Local persistence failed after external charge." : reason.Trim(),
            Status = PaymentReconciliationStatus.PendingRefund,
            AttemptCount = 0,
            CreatedAtUtc = utcNow
        };
    }

    public Result MarkRefunded(DateTime utcNow)
    {
        if (Status == PaymentReconciliationStatus.Refunded)
        {
            return Result.Success();
        }

        Status = PaymentReconciliationStatus.Refunded;
        ResolvedAtUtc = utcNow;
        LastError = null;
        AttemptCount++;
        return Result.Success();
    }

    public void RecordAttemptFailure(string error, int maxAttempts = 5)
    {
        AttemptCount++;
        LastError = error;
        if (AttemptCount >= maxAttempts)
        {
            Status = PaymentReconciliationStatus.Failed;
        }
    }
}
