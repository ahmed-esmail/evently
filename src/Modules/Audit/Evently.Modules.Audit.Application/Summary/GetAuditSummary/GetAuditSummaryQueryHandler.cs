using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;

namespace Evently.Modules.Audit.Application.Summary.GetAuditSummary;

internal sealed class GetAuditSummaryQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<GetAuditSummaryQuery, AuditSummaryResponse>
{
    public async Task<Result<AuditSummaryResponse>> Handle(
        GetAuditSummaryQuery request,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        const string totalsSql =
            $"""
             SELECT
                 COUNT(*) AS {nameof(AuditTotalsRow.TotalEvents)},
                 COUNT(DISTINCT stream_id) AS {nameof(AuditTotalsRow.TotalStreams)},
                 (SELECT COUNT(*) FROM audit.entity_timelines) AS {nameof(AuditTotalsRow.TotalEntities)},
                 MAX(occurred_on_utc) AS {nameof(AuditTotalsRow.LastEventOccurredOnUtc)}
             FROM audit.stored_events
             """;

        AuditTotalsRow totals = await connection.QuerySingleAsync<AuditTotalsRow>(totalsSql);

        const string byModuleSql =
            $"""
             SELECT
                 source_module AS {nameof(ModuleEventCountResponse.SourceModule)},
                 COUNT(*) AS {nameof(ModuleEventCountResponse.EventCount)}
             FROM audit.stored_events
             GROUP BY source_module
             ORDER BY COUNT(*) DESC, source_module ASC
             """;

        List<ModuleEventCountResponse> eventsByModule =
            (await connection.QueryAsync<ModuleEventCountResponse>(byModuleSql)).AsList();

        const string byTypeSql =
            $"""
             SELECT
                 event_type AS {nameof(EventTypeCountResponse.EventType)},
                 COUNT(*) AS {nameof(EventTypeCountResponse.EventCount)}
             FROM audit.stored_events
             GROUP BY event_type
             ORDER BY COUNT(*) DESC, event_type ASC
             """;

        List<EventTypeCountResponse> eventsByType =
            (await connection.QueryAsync<EventTypeCountResponse>(byTypeSql)).AsList();

        return new AuditSummaryResponse(
            totals.TotalEvents,
            totals.TotalStreams,
            totals.TotalEntities,
            totals.LastEventOccurredOnUtc,
            eventsByModule,
            eventsByType);
    }

    private sealed record AuditTotalsRow(
        long TotalEvents,
        long TotalStreams,
        long TotalEntities,
        DateTime? LastEventOccurredOnUtc);
}
