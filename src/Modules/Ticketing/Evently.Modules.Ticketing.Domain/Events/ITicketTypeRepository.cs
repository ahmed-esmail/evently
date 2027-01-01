namespace Evently.Modules.Ticketing.Domain.Events;

public interface ITicketTypeRepository
{
    Task<TicketType?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<TicketType?> GetWithLockAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, TicketType>> GetByIdsAsync(
        Guid[] ids,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, TicketType>> GetByIdsWithLockAsync(
        Guid[] ids,
        bool failFastOnContention = true,
        CancellationToken cancellationToken = default);

    void InsertRange(IEnumerable<TicketType> ticketTypes);
}
