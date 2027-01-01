using Evently.Modules.Ticketing.Domain.Events;

namespace Evently.Modules.Ticketing.Domain.Tickets;

public interface ITicketRepository
{
    Task<IEnumerable<Ticket>> GetForEventAsync(Event @event, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Ticket>> GetUnarchivedBatchForEventAsync(
        Event @event,
        int batchSize,
        CancellationToken cancellationToken = default);

    void InsertRange(IEnumerable<Ticket> tickets);
}
