using Evently.Common.Application.Messaging;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;

public sealed record GetPaymentReconciliationsQuery(
    PaymentReconciliationStatus? Status = null,
    int Limit = 50,
    int Offset = 0) : IQuery<IReadOnlyCollection<PaymentReconciliationResponse>>;

public sealed record PaymentReconciliationResponse(
    Guid Id,
    Guid ReservationId,
    Guid CustomerId,
    Guid TransactionId,
    decimal Amount,
    string Currency,
    string Reason,
    PaymentReconciliationStatus Status,
    int AttemptCount,
    string? LastError,
    DateTime CreatedAtUtc,
    DateTime? ResolvedAtUtc);
