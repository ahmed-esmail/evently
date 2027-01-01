namespace Evently.Modules.Ticketing.Domain.Orders;

public interface IOrderRepository
{
    Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Order?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Order>> GetByIdsWithLockAsync(
        Guid[] ids,
        CancellationToken cancellationToken = default);

    Task<Order?> GetByIdempotencyKeyAsync(
        Guid customerId,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    void Insert(Order order);
}
