using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Ticketing.Infrastructure.Reservations;

internal sealed class TicketReservationRepository(TicketingDbContext context) : ITicketReservationRepository
{
    public async Task<TicketReservation?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.TicketReservations
            .Include(r => r.Items)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<TicketReservation?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        List<TicketReservation> rows = await context.TicketReservations
            .FromSql(
                $"""
                SELECT id, customer_id, order_id, idempotency_key, status, total_price, currency,
                       created_at_utc, expires_at_utc, confirmed_at_utc, released_at_utc,
                       payment_transaction_id, failure_reason
                FROM ticketing.ticket_reservations
                WHERE id = {id}
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        TicketReservation? reservation = rows.Select(r => context.TrackLocked(r, r.Id)).SingleOrDefault();
        if (reservation is not null)
        {
            await context.Entry(reservation)
                .Collection(r => r.Items)
                .LoadAsync(cancellationToken);
        }

        return reservation;
    }

    public async Task<TicketReservation?> GetByIdempotencyKeyAsync(
        Guid customerId,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await context.TicketReservations
            .Include(r => r.Items)
            .SingleOrDefaultAsync(
                r => r.CustomerId == customerId && r.IdempotencyKey == idempotencyKey,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<TicketReservation>> GetExpiredBatchWithLockAsync(
        DateTime utcNow,
        DateTime paymentPendingCutoffUtc,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        int activeStatus = (int)ReservationStatus.Active;
        int paymentPendingStatus = (int)ReservationStatus.PaymentPending;

        List<TicketReservation> rows = await context.TicketReservations
            .FromSql(
                $"""
                SELECT id, customer_id, order_id, idempotency_key, status, total_price, currency,
                       created_at_utc, expires_at_utc, confirmed_at_utc, released_at_utc,
                       payment_transaction_id, failure_reason
                FROM ticketing.ticket_reservations
                WHERE (status = {activeStatus} AND expires_at_utc <= {utcNow})
                   OR (status = {paymentPendingStatus} AND expires_at_utc <= {paymentPendingCutoffUtc})
                ORDER BY expires_at_utc, id
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        var tracked = rows.Select(r => context.TrackLocked(r, r.Id)).ToList();
        Guid[] reservationIds = tracked.Select(r => r.Id).ToArray();

        await context.TicketReservationItems
            .Where(i => reservationIds.Contains(i.ReservationId))
            .ToListAsync(cancellationToken);

        return tracked;
    }

    public void Insert(TicketReservation reservation)
    {
        context.TicketReservations.Add(reservation);
    }
}
