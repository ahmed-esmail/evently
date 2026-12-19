using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Audit.Domain.Streams;

namespace Evently.Modules.Audit.Application.Streams.GetAuditStream;

internal sealed class GetAuditStreamQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<GetAuditStreamQuery, AuditStreamResponse>
{
    public async Task<Result<AuditStreamResponse>> Handle(
        GetAuditStreamQuery request,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        const string sql =
            $"""
             SELECT
                 id AS {nameof(StoredEventResponse.Id)},
                 stream_id AS {nameof(StoredEventResponse.StreamId)},
                 version AS {nameof(StoredEventResponse.Version)},
                 event_type AS {nameof(StoredEventResponse.EventType)},
                 entity_type AS {nameof(StoredEventResponse.EntityType)},
                 entity_id AS {nameof(StoredEventResponse.EntityId)},
                 source_module AS {nameof(StoredEventResponse.SourceModule)},
                 payload::text AS {nameof(StoredEventResponse.Payload)},
                 metadata::text AS {nameof(StoredEventResponse.Metadata)},
                 actor_id AS {nameof(StoredEventResponse.ActorId)},
                 occurred_on_utc AS {nameof(StoredEventResponse.OccurredOnUtc)},
                 recorded_on_utc AS {nameof(StoredEventResponse.RecordedOnUtc)}
             FROM audit.stored_events
             WHERE stream_id = @StreamId
               AND (@FromVersion IS NULL OR version >= @FromVersion)
             ORDER BY version ASC
             """;

        List<StoredEventResponse> events = (await connection.QueryAsync<StoredEventResponse>(sql, request)).AsList();

        if (events.Count == 0)
        {
            return Result.Failure<AuditStreamResponse>(AuditErrors.StreamNotFound(request.StreamId));
        }

        long currentVersion = events[^1].Version;

        return new AuditStreamResponse(
            request.StreamId,
            currentVersion,
            events.Count,
            events);
    }
}
