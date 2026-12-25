using Evently.Modules.Attendance.Domain.Tickets;
using Evently.Modules.Attendance.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Attendance.Infrastructure.Tickets;

internal sealed class TicketRepository(AttendanceDbContext context) : ITicketRepository
{
    public async Task<Ticket?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await context.Tickets.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<Ticket?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        List<Ticket> tickets = await context.Tickets
            .FromSql(
                $"""
                SELECT id, attendee_id, event_id, code, used_at_utc
                FROM attendance.tickets
                WHERE id = {id}
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);

        return tickets.SingleOrDefault();
    }

    public void Insert(Ticket ticket)
    {
        context.Tickets.Add(ticket);
    }

    public void Remove(Ticket ticket)
    {
        context.Tickets.Remove(ticket);
    }
}
