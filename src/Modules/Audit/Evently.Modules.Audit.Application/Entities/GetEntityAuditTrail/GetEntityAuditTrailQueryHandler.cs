using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Application.Entities.GetEntityAuditTrail;

internal sealed class GetEntityAuditTrailQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<GetEntityAuditTrailQuery, EntityAuditTrailResponse>
{
    public async Task<Result<EntityAuditTrailResponse>> Handle(
        GetEntityAuditTrailQuery request,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        const string timelineSql =
            $"""
             SELECT
                 entity_type AS {nameof(EntityTimelineRow.EntityType)},
                 entity_id AS {nameof(EntityTimelineRow.EntityId)},
                 stream_id AS {nameof(EntityTimelineRow.StreamId)},
                 event_count AS {nameof(EntityTimelineRow.EventCount)},
                 latest_version AS {nameof(EntityTimelineRow.LatestVersion)},
                 last_event_type AS {nameof(EntityTimelineRow.LastEventType)},
                 last_source_module AS {nameof(EntityTimelineRow.LastSourceModule)},
                 last_actor_id AS {nameof(EntityTimelineRow.LastActorId)},
                 first_event_on_utc AS {nameof(EntityTimelineRow.FirstEventOnUtc)},
                 last_event_on_utc AS {nameof(EntityTimelineRow.LastEventOnUtc)}
             FROM audit.entity_timelines
             WHERE entity_type = @EntityType
               AND entity_id = @EntityId
             """;

        EntityTimelineRow? timeline = await connection.QuerySingleOrDefaultAsync<EntityTimelineRow>(
            timelineSql,
            request);

        if (timeline is null)
        {
            return Result.Failure<EntityAuditTrailResponse>(
                AuditErrors.EntityNotFound(request.EntityType, request.EntityId));
        }

        const string entriesSql =
            $"""
             SELECT
                 id AS {nameof(AuditEntryResponse.Id)},
                 stream_id AS {nameof(AuditEntryResponse.StreamId)},
                 version AS {nameof(AuditEntryResponse.Version)},
                 event_type AS {nameof(AuditEntryResponse.EventType)},
                 entity_type AS {nameof(AuditEntryResponse.EntityType)},
                 entity_id AS {nameof(AuditEntryResponse.EntityId)},
                 source_module AS {nameof(AuditEntryResponse.SourceModule)},
                 summary AS {nameof(AuditEntryResponse.Summary)},
                 payload::text AS {nameof(AuditEntryResponse.Payload)},
                 metadata::text AS {nameof(AuditEntryResponse.Metadata)},
                 actor_id AS {nameof(AuditEntryResponse.ActorId)},
                 occurred_on_utc AS {nameof(AuditEntryResponse.OccurredOnUtc)},
                 recorded_on_utc AS {nameof(AuditEntryResponse.RecordedOnUtc)}
             FROM audit.audit_entries
             WHERE entity_type = @EntityType
               AND entity_id = @EntityId
             ORDER BY version ASC
             """;

        List<AuditEntryResponse> entries = (await connection.QueryAsync<AuditEntryResponse>(
            entriesSql,
            request)).AsList();

        return new EntityAuditTrailResponse(
            timeline.EntityType,
            timeline.EntityId,
            timeline.StreamId,
            timeline.EventCount,
            timeline.LatestVersion,
            timeline.LastEventType,
            timeline.LastSourceModule,
            timeline.LastActorId,
            timeline.FirstEventOnUtc,
            timeline.LastEventOnUtc,
            entries);
    }

    private sealed record EntityTimelineRow(
        string EntityType,
        string EntityId,
        string StreamId,
        long EventCount,
        long LatestVersion,
        string LastEventType,
        string LastSourceModule,
        string? LastActorId,
        DateTime FirstEventOnUtc,
        DateTime LastEventOnUtc);
}
