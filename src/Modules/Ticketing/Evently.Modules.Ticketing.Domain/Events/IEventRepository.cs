namespace Evently.Modules.Ticketing.Domain.Events;

public interface IEventRepository
{
    Task<Event?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Event?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Event?> GetWithShareLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Event>> GetForTicketTypesWithShareLockAsync(
        IReadOnlyCollection<Guid> ticketTypeIds,
        CancellationToken cancellationToken = default);

    void Insert(Event @event);
}
