using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.Audit.Infrastructure.Streams;

internal sealed class AuditEventStore(AuditDbContext context) : IAuditEventStore
{
    public async Task<AuditStream> LoadStreamAsync(string streamId, CancellationToken cancellationToken = default)
    {
        List<StoredEvent> storedEvents = await context.StoredEvents
            .AsNoTracking()
            .Where(e => e.StreamId == streamId)
            .OrderBy(e => e.Version)
            .ToListAsync(cancellationToken);

        return AuditStream.Rehydrate(streamId, storedEvents).Value;
    }

    public async Task<long> GetCurrentVersionAsync(string streamId, CancellationToken cancellationToken = default)
    {
        long? maxVersion = await context.StoredEvents
            .AsNoTracking()
            .Where(e => e.StreamId == streamId)
            .Select(e => (long?)e.Version)
            .MaxAsync(cancellationToken);

        return maxVersion ?? ExpectedVersion.NoStream;
    }

    public Task<bool> EventExistsAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        return context.StoredEvents
            .AsNoTracking()
            .AnyAsync(e => e.Id == eventId, cancellationToken);
    }

    public async Task<IReadOnlyList<StoredEvent>> ReadAllEventsAsync(CancellationToken cancellationToken = default)
    {
        return await context.StoredEvents
            .AsNoTracking()
            .OrderBy(e => e.RecordedOnUtc)
            .ThenBy(e => e.Version)
            .ToListAsync(cancellationToken);
    }

    public void Append(StoredEvent storedEvent)
    {
        context.StoredEvents.Add(storedEvent);
    }
}
