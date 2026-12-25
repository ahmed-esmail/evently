using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Ticketing.Infrastructure.Events;

internal sealed class EventRepository(TicketingDbContext context) : IEventRepository
{
    public async Task<Event?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.Events.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
    }

    public async Task<Event?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        List<Event> events = await context.Events
            .FromSql(
                $"""
                SELECT id, title, description, location, starts_at_utc, ends_at_utc, canceled
                FROM ticketing.events
                WHERE id = {id}
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);

        return events.SingleOrDefault();
    }

    public async Task<Event?> GetWithShareLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        List<Event> events = await context.Events
            .FromSql(
                $"""
                SELECT id, title, description, location, starts_at_utc, ends_at_utc, canceled
                FROM ticketing.events
                WHERE id = {id}
                FOR SHARE
                """)
            .ToListAsync(cancellationToken);

        return events.SingleOrDefault();
    }

    public async Task<IReadOnlyCollection<Event>> GetForTicketTypesWithShareLockAsync(
        IReadOnlyCollection<Guid> ticketTypeIds,
        CancellationToken cancellationToken = default)
    {
        if (ticketTypeIds.Count == 0)
        {
            return [];
        }

        Guid[] ids = ticketTypeIds.Distinct().ToArray();

        return await context.Events
            .FromSql(
                $"""
                SELECT e.id, e.title, e.description, e.location, e.starts_at_utc, e.ends_at_utc, e.canceled
                FROM ticketing.events e
                WHERE e.id IN (
                    SELECT DISTINCT tt.event_id
                    FROM ticketing.ticket_types tt
                    WHERE tt.id = ANY({ids})
                )
                ORDER BY e.id
                FOR SHARE
                """)
            // A cancellation may have committed since the event was first tracked in this scope.
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public void Insert(Event @event)
    {
        context.Events.Add(@event);
    }
}
