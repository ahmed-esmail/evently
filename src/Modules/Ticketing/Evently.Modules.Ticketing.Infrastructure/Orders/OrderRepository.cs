using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Ticketing.Infrastructure.Orders;

internal sealed class OrderRepository(TicketingDbContext context) : IOrderRepository
{
    public async Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.Orders
            .Include(o => o.OrderItems)
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public async Task<Order?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Order> orders = await GetByIdsWithLockAsync([id], cancellationToken);
        Order? order = orders.GetValueOrDefault(id);

        if (order is not null)
        {
            await context.Entry(order)
                .Collection(o => o.OrderItems)
                .LoadAsync(cancellationToken);
        }

        return order;
    }

    public async Task<IReadOnlyDictionary<Guid, Order>> GetByIdsWithLockAsync(
        Guid[] ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, Order>();
        }

        return await context.Orders
            .FromSql(
                $"""
                SELECT id, customer_id, idempotency_key, status, total_price, currency, tickets_issued, created_at_utc
                FROM ticketing.orders
                WHERE id = ANY({ids})
                ORDER BY id
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToDictionaryAsync(o => o.Id, o => context.TrackLocked(o, o.Id), cancellationToken);
    }

    public async Task<Order?> GetByIdempotencyKeyAsync(
        Guid customerId,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await context.Orders
            .Include(o => o.OrderItems)
            .SingleOrDefaultAsync(
                o => o.CustomerId == customerId && o.IdempotencyKey == idempotencyKey,
                cancellationToken);
    }

    public void Insert(Order order)
    {
        context.Orders.Add(order);
    }
}
