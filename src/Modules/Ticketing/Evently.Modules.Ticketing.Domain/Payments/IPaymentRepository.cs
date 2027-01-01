using Evently.Modules.Ticketing.Domain.Events;

namespace Evently.Modules.Ticketing.Domain.Payments;

public interface IPaymentRepository
{
    Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Payment?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<EventPayment>> GetForEventWithLockAsync(
        Event @event,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<EventPayment>> GetUnrefundedBatchForEventWithLockAsync(
        Event @event,
        int maxOrderBatchSize,
        Guid? afterOrderId = null,
        CancellationToken cancellationToken = default);

    Task<decimal> GetOtherRefundsAsync(Payment payment, CancellationToken cancellationToken = default);

    void Insert(Payment payment);
}
