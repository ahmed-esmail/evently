using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Evently.Modules.Ticketing.Infrastructure.Events;

internal sealed class TicketTypeRepository(TicketingDbContext context) : ITicketTypeRepository
{
    private const string LockNotAvailableSqlState = "55P03";

    public async Task<TicketType?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.TicketTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<TicketType?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            List<TicketType> rows = await context
                .TicketTypes
                .FromSql(
                    $"""
                    SELECT id, event_id, name, price, currency, quantity, available_quantity
                    FROM ticketing.ticket_types
                    WHERE id = {id}
                    FOR UPDATE NOWAIT
                    """)
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            return rows.Select(t => context.TrackLocked(t, t.Id)).SingleOrDefault();
        }
        catch (PostgresException ex) when (ex.SqlState == LockNotAvailableSqlState)
        {
            throw new InventoryContestedException(id, ex);
        }
    }

    public async Task<IReadOnlyDictionary<Guid, TicketType>> GetByIdsAsync(
        Guid[] ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, TicketType>();
        }

        return await context.TicketTypes
            .Where(t => ids.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, TicketType>> GetByIdsWithLockAsync(
        Guid[] ids,
        bool failFastOnContention = true,
        CancellationToken cancellationToken = default)
    {
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, TicketType>();
        }

        Guid[] orderedIds = ids.Distinct().OrderBy(id => id).ToArray();

        try
        {
            IQueryable<TicketType> query = failFastOnContention
                ? context.TicketTypes.FromSql(
                    $"""
                    SELECT id, event_id, name, price, currency, quantity, available_quantity
                    FROM ticketing.ticket_types
                    WHERE id = ANY({orderedIds})
                    ORDER BY id
                    FOR UPDATE NOWAIT
                    """)
                : context.TicketTypes.FromSql(
                    $"""
                    SELECT id, event_id, name, price, currency, quantity, available_quantity
                    FROM ticketing.ticket_types
                    WHERE id = ANY({orderedIds})
                    ORDER BY id
                    FOR UPDATE
                    """);

            List<TicketType> rows = await query
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            return rows.ToDictionary(t => t.Id, t => context.TrackLocked(t, t.Id));
        }
        catch (PostgresException ex) when (ex.SqlState == LockNotAvailableSqlState)
        {
            throw new InventoryContestedException(orderedIds[0], ex);
        }
    }

    public void InsertRange(IEnumerable<TicketType> ticketTypes)
    {
        context.TicketTypes.AddRange(ticketTypes);
    }
}
