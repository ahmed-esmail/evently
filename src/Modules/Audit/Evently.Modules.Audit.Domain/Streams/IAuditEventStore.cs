namespace Evently.Modules.Audit.Domain.Streams;

public interface IAuditEventStore
{
    Task<AuditStream> LoadStreamAsync(string streamId, CancellationToken cancellationToken = default);

    Task<long> GetCurrentVersionAsync(string streamId, CancellationToken cancellationToken = default);

    Task<bool> EventExistsAsync(Guid eventId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StoredEvent>> ReadAllEventsAsync(CancellationToken cancellationToken = default);

    void Append(StoredEvent storedEvent);
}
