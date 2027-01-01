using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Reservations;

namespace Evently.Modules.Ticketing.Application.Reservations.GetReservation;

internal sealed class GetReservationQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<GetReservationQuery, ReservationResponse>
{
    public async Task<Result<ReservationResponse>> Handle(
        GetReservationQuery request,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        const string reservationSql = """
            SELECT
                id AS Id,
                customer_id AS CustomerId,
                order_id AS OrderId,
                status AS Status,
                total_price AS TotalPrice,
                currency AS Currency,
                created_at_utc AS CreatedAtUtc,
                expires_at_utc AS ExpiresAtUtc,
                confirmed_at_utc AS ConfirmedAtUtc,
                released_at_utc AS ReleasedAtUtc,
                failure_reason AS FailureReason
            FROM ticketing.ticket_reservations
            WHERE id = @ReservationId AND customer_id = @CustomerId
            """;

        ReservationRow? row = await connection.QuerySingleOrDefaultAsync<ReservationRow>(
            new CommandDefinition(reservationSql, request, cancellationToken: cancellationToken));

        if (row is null)
        {
            return Result.Failure<ReservationResponse>(ReservationErrors.NotFound(request.ReservationId));
        }

        const string itemsSql = """
            SELECT
                id AS Id,
                event_id AS EventId,
                ticket_type_id AS TicketTypeId,
                quantity AS Quantity,
                unit_price AS UnitPrice,
                price AS Price,
                currency AS Currency
            FROM ticketing.ticket_reservation_items
            WHERE reservation_id = @ReservationId
            ORDER BY id
            """;

        List<ReservationItemResponse> items = (await connection.QueryAsync<ReservationItemResponse>(
            new CommandDefinition(itemsSql, new { request.ReservationId }, cancellationToken: cancellationToken))).AsList();

        return new ReservationResponse(
            row.Id,
            row.CustomerId,
            row.OrderId,
            row.Status,
            row.TotalPrice,
            row.Currency,
            row.CreatedAtUtc,
            row.ExpiresAtUtc,
            row.ConfirmedAtUtc,
            row.ReleasedAtUtc,
            row.FailureReason,
            items);
    }

    private sealed record ReservationRow(
        Guid Id,
        Guid CustomerId,
        Guid? OrderId,
        ReservationStatus Status,
        decimal TotalPrice,
        string Currency,
        DateTime CreatedAtUtc,
        DateTime ExpiresAtUtc,
        DateTime? ConfirmedAtUtc,
        DateTime? ReleasedAtUtc,
        string? FailureReason);
}
