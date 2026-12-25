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
        List<Order> orders = await context.Orders
            .FromSql(
                $"""
                SELECT id, customer_id, status, total_price, currency, tickets_issued, created_at_utc
                FROM ticketing.orders
                WHERE id = {id}
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);

        Order? order = orders.SingleOrDefault();

        if (order is not null)
        {
            await context.Entry(order)
                .Collection(o => o.OrderItems)
                .LoadAsync(cancellationToken);
        }

        return order;
    }

    public void Insert(Order order)
    {
        context.Orders.Add(order);
    }
}
