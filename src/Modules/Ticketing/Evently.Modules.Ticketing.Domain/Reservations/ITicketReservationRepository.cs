namespace Evently.Modules.Ticketing.Domain.Reservations;

public interface ITicketReservationRepository
{
    Task<TicketReservation?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<TicketReservation?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<TicketReservation?> GetByIdempotencyKeyAsync(
        Guid customerId,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<TicketReservation>> GetExpiredBatchWithLockAsync(
        DateTime utcNow,
        DateTime paymentPendingCutoffUtc,
        int batchSize,
        CancellationToken cancellationToken = default);

    void Insert(TicketReservation reservation);
}
