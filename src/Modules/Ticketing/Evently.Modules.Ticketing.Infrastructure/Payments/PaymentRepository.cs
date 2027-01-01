using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentRepository(TicketingDbContext context) : IPaymentRepository
{
    public async Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.Payments.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<Payment?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        List<Payment> payments = await context.Payments
            .FromSql(
                $"""
                SELECT id, order_id, transaction_id, amount, currency, amount_refunded, created_at_utc, refunded_at_utc
                FROM ticketing.payments
                WHERE id = {id}
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return payments.Select(p => context.TrackLocked(p, p.Id)).SingleOrDefault();
    }

    public async Task<IReadOnlyCollection<EventPayment>> GetForEventWithLockAsync(
        Event @event,
        CancellationToken cancellationToken = default)
    {
        List<Payment> payments = await context.Payments
            .FromSql(
                $"""
                SELECT p.id, p.order_id, p.transaction_id, p.amount, p.currency, p.amount_refunded, p.created_at_utc, p.refunded_at_utc
                FROM ticketing.payments p
                WHERE p.order_id IN (
                    SELECT DISTINCT oi.order_id
                    FROM ticketing.order_items oi
                    INNER JOIN ticketing.ticket_types tt ON tt.id = oi.ticket_type_id
                    WHERE tt.event_id = {@event.Id}
                )
                ORDER BY p.id
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        if (payments.Count == 0)
        {
            return [];
        }

        payments = payments.Select(p => context.TrackLocked(p, p.Id)).ToList();
        Guid[] paymentIds = payments.Select(p => p.Id).ToArray();
        Guid[] orderIds = payments.Select(p => p.OrderId).Distinct().ToArray();

        // Load event refund markers after acquiring FOR UPDATE locks on payments so committed concurrent refunds are visible.
        await context.PaymentEventRefunds
            .Where(r => paymentIds.Contains(r.PaymentId) && r.EventId == @event.Id)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, decimal> eventOrderTotals = await (
            from orderItem in context.OrderItems
            join ticketType in context.TicketTypes on orderItem.TicketTypeId equals ticketType.Id
            where orderIds.Contains(orderItem.OrderId) && ticketType.EventId == @event.Id
            group orderItem by orderItem.OrderId into orderGroup
            select new
            {
                OrderId = orderGroup.Key,
                TotalAmount = orderGroup.Sum(oi => oi.Price)
            })
            .ToDictionaryAsync(x => x.OrderId, x => x.TotalAmount, cancellationToken);

        return payments
            .Select(payment => new EventPayment(payment, eventOrderTotals.GetValueOrDefault(payment.OrderId)))
            .ToList();
    }

    public async Task<IReadOnlyCollection<EventPayment>> GetUnrefundedBatchForEventWithLockAsync(
        Event @event,
        int maxOrderBatchSize,
        Guid? afterOrderId = null,
        CancellationToken cancellationToken = default)
    {
        int batchLimit = Math.Clamp(maxOrderBatchSize, 1, 500);

        List<Payment> payments = await context.Payments
            .FromSql(
                $"""
                SELECT p.id, p.order_id, p.transaction_id, p.amount, p.currency, p.amount_refunded, p.created_at_utc, p.refunded_at_utc
                FROM ticketing.payments p
                WHERE p.order_id IN (
                    SELECT DISTINCT oi.order_id
                    FROM ticketing.order_items oi
                    INNER JOIN ticketing.ticket_types tt ON tt.id = oi.ticket_type_id
                    WHERE tt.event_id = {@event.Id}
                      AND ({afterOrderId}::uuid IS NULL OR oi.order_id > {afterOrderId}::uuid)
                    ORDER BY oi.order_id
                    LIMIT {batchLimit}
                )
                ORDER BY p.id
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        if (payments.Count == 0)
        {
            return [];
        }

        payments = payments.Select(p => context.TrackLocked(p, p.Id)).ToList();
        Guid[] paymentIds = payments.Select(p => p.Id).ToArray();
        Guid[] orderIds = payments.Select(p => p.OrderId).Distinct().ToArray();

        await context.PaymentEventRefunds
            .Where(r => paymentIds.Contains(r.PaymentId) && r.EventId == @event.Id)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, decimal> eventOrderTotals = await (
            from orderItem in context.OrderItems
            join ticketType in context.TicketTypes on orderItem.TicketTypeId equals ticketType.Id
            where orderIds.Contains(orderItem.OrderId) && ticketType.EventId == @event.Id
            group orderItem by orderItem.OrderId into orderGroup
            select new
            {
                OrderId = orderGroup.Key,
                TotalAmount = orderGroup.Sum(oi => oi.Price)
            })
            .ToDictionaryAsync(x => x.OrderId, x => x.TotalAmount, cancellationToken);

        return payments
            .Select(payment => new EventPayment(payment, eventOrderTotals.GetValueOrDefault(payment.OrderId)))
            .ToList();
    }

    public Task<decimal> GetOtherRefundsAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        return context.Payments
            .Where(p => p.OrderId == payment.OrderId && p.Id != payment.Id)
            .SumAsync(p => p.AmountRefunded ?? 0m, cancellationToken);
    }

    public void Insert(Payment payment)
    {
        context.Payments.Add(payment);
    }
}
