using Evently.Common.Domain;

namespace Evently.Modules.Audit.Domain.Projections;

public sealed class EntityTimeline : Entity
{
    private EntityTimeline()
    {
    }

    public string EntityType { get; private set; }

    public string EntityId { get; private set; }

    public string StreamId { get; private set; }

    public long EventCount { get; private set; }

    public long LatestVersion { get; private set; }

    public string LastEventType { get; private set; }

    public string LastSourceModule { get; private set; }

    public string? LastActorId { get; private set; }

    public DateTime FirstEventOnUtc { get; private set; }

    public DateTime LastEventOnUtc { get; private set; }

    public static EntityTimeline Create(
        string entityType,
        string entityId,
        string streamId,
        long version,
        string eventType,
        string sourceModule,
        string? actorId,
        DateTime occurredOnUtc)
    {
        return new EntityTimeline
        {
            EntityType = entityType,
            EntityId = entityId,
            StreamId = streamId,
            EventCount = 1,
            LatestVersion = version,
            LastEventType = eventType,
            LastSourceModule = sourceModule,
            LastActorId = actorId,
            FirstEventOnUtc = occurredOnUtc,
            LastEventOnUtc = occurredOnUtc
        };
    }

    public void ApplyEvent(
        long version,
        string eventType,
        string sourceModule,
        string? actorId,
        DateTime occurredOnUtc)
    {
        EventCount++;

        if (occurredOnUtc < FirstEventOnUtc)
        {
            FirstEventOnUtc = occurredOnUtc;
        }

        if (version >= LatestVersion)
        {
            LatestVersion = version;
            LastEventType = eventType;
            LastSourceModule = sourceModule;
            LastActorId = actorId;
            LastEventOnUtc = occurredOnUtc;
        }
    }
}
