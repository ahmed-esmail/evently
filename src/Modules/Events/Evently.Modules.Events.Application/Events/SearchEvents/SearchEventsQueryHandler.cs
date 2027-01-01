using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Application.Pagination;
using Evently.Common.Domain;
using Evently.Modules.Events.Application.Events.GetEvents;
using Evently.Modules.Events.Domain.Events;

namespace Evently.Modules.Events.Application.Events.SearchEvents;

internal sealed class SearchEventsQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<SearchEventsQuery, SearchEventsResponse>
{
    public async Task<Result<SearchEventsResponse>> Handle(
        SearchEventsQuery request,
        CancellationToken cancellationToken)
    {
        int pageSize = Math.Clamp(request.PageSize, 1, 100);

        CursorToken? decodedCursor = null;
        if (!string.IsNullOrWhiteSpace(request.Cursor))
        {
            if (!CursorToken.TryDecode(request.Cursor, out CursorToken token))
            {
                return Result.Failure<SearchEventsResponse>(
                    Error.Problem("Events.InvalidCursor", "The provided pagination cursor is invalid."));
            }

            decodedCursor = token;
        }

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        if (decodedCursor.HasValue)
        {
            var cursorParams = new CursorSearchParameters(
                (int)EventStatus.Published,
                request.CategoryId,
                request.StartDate?.Date,
                request.EndDate?.Date,
                decodedCursor.Value.TimestampUtc,
                decodedCursor.Value.Id,
                pageSize + 1);

            List<EventResponse> rows = await GetEventsByCursorAsync(connection, cursorParams, cancellationToken);
            bool hasNextPage = rows.Count > pageSize;
            if (hasNextPage)
            {
                rows.RemoveAt(rows.Count - 1);
            }

            string? nextCursor = hasNextPage && rows.Count > 0
                ? new CursorToken(rows[^1].StartsAtUtc, rows[^1].Id).Encode()
                : null;

            return new SearchEventsResponse(
                Page: 1,
                PageSize: pageSize,
                TotalCount: -1,
                Events: rows,
                NextCursor: nextCursor,
                HasNextPage: hasNextPage);
        }

        int page = Math.Max(1, request.Page);

        var parameters = new SearchEventsParameters(
            (int)EventStatus.Published,
            request.CategoryId,
            request.StartDate?.Date,
            request.EndDate?.Date,
            pageSize,
            (page - 1) * pageSize);

        List<EventResponse> events = await GetEventsAsync(connection, parameters, cancellationToken);
        int totalCount = await CountEventsAsync(connection, parameters, cancellationToken);

        bool hasMore = page * pageSize < totalCount;
        string? pageNextCursor = hasMore && events.Count > 0
            ? new CursorToken(events[^1].StartsAtUtc, events[^1].Id).Encode()
            : null;

        return new SearchEventsResponse(page, pageSize, totalCount, events, pageNextCursor, hasMore);
    }

    private static async Task<List<EventResponse>> GetEventsAsync(
        DbConnection connection,
        SearchEventsParameters parameters,
        CancellationToken cancellationToken)
    {
        const string sql =
            $"""
             SELECT
                 id AS {nameof(EventResponse.Id)},
                 category_id AS {nameof(EventResponse.CategoryId)},
                 title AS {nameof(EventResponse.Title)},
                 description AS {nameof(EventResponse.Description)},
                 location AS {nameof(EventResponse.Location)},
                 starts_at_utc AS {nameof(EventResponse.StartsAtUtc)},
                 ends_at_utc AS {nameof(EventResponse.EndsAtUtc)}
             FROM events.events
             WHERE
                status = @Status AND
                (@CategoryId IS NULL OR category_id = @CategoryId) AND
                (@StartDate::timestamp IS NULL OR starts_at_utc >= @StartDate::timestamp) AND
                (@EndDate::timestamp IS NULL OR ends_at_utc <= @EndDate::timestamp)
             ORDER BY starts_at_utc ASC, id ASC
             OFFSET @Skip
             LIMIT @Take
             """;

        return (await connection.QueryAsync<EventResponse>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).AsList();
    }

    private static async Task<List<EventResponse>> GetEventsByCursorAsync(
        DbConnection connection,
        CursorSearchParameters parameters,
        CancellationToken cancellationToken)
    {
        const string sql =
            $"""
             SELECT
                 id AS {nameof(EventResponse.Id)},
                 category_id AS {nameof(EventResponse.CategoryId)},
                 title AS {nameof(EventResponse.Title)},
                 description AS {nameof(EventResponse.Description)},
                 location AS {nameof(EventResponse.Location)},
                 starts_at_utc AS {nameof(EventResponse.StartsAtUtc)},
                 ends_at_utc AS {nameof(EventResponse.EndsAtUtc)}
             FROM events.events
             WHERE
                status = @Status AND
                (@CategoryId IS NULL OR category_id = @CategoryId) AND
                (@StartDate::timestamp IS NULL OR starts_at_utc >= @StartDate::timestamp) AND
                (@EndDate::timestamp IS NULL OR ends_at_utc <= @EndDate::timestamp) AND
                (starts_at_utc, id) > (@CursorStartsAtUtc, @CursorId)
             ORDER BY starts_at_utc ASC, id ASC
             LIMIT @TakePlusOne
             """;

        return (await connection.QueryAsync<EventResponse>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).AsList();
    }

    private static async Task<int> CountEventsAsync(
        DbConnection connection,
        SearchEventsParameters parameters,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            SELECT COUNT(*)
            FROM events.events
            WHERE
               status = @Status AND
               (@CategoryId IS NULL OR category_id = @CategoryId) AND
               (@StartDate::timestamp IS NULL OR starts_at_utc >= @StartDate::timestamp) AND
               (@EndDate::timestamp IS NULL OR ends_at_utc <= @EndDate::timestamp)
            """;

        return await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    private sealed record SearchEventsParameters(
        int Status,
        Guid? CategoryId,
        DateTime? StartDate,
        DateTime? EndDate,
        int Take,
        int Skip);

    private sealed record CursorSearchParameters(
        int Status,
        Guid? CategoryId,
        DateTime? StartDate,
        DateTime? EndDate,
        DateTime CursorStartsAtUtc,
        Guid CursorId,
        int TakePlusOne);
}
