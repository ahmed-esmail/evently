using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;

internal sealed class GetPaymentReconciliationsQueryHandler(IDbConnectionFactory dbConnectionFactory)
    : IQueryHandler<GetPaymentReconciliationsQuery, IReadOnlyCollection<PaymentReconciliationResponse>>
{
    public async Task<Result<IReadOnlyCollection<PaymentReconciliationResponse>>> Handle(
        GetPaymentReconciliationsQuery request,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

        const string sql = """
            SELECT
                id AS Id,
                reservation_id AS ReservationId,
                customer_id AS CustomerId,
                transaction_id AS TransactionId,
                amount AS Amount,
                currency AS Currency,
                reason AS Reason,
                status AS Status,
                attempt_count AS AttemptCount,
                last_error AS LastError,
                created_at_utc AS CreatedAtUtc,
                resolved_at_utc AS ResolvedAtUtc
            FROM ticketing.payment_reconciliations
            WHERE (@Status IS NULL OR status = @Status)
            ORDER BY created_at_utc DESC, id DESC
            LIMIT @Limit
            OFFSET @Offset
            """;

        List<PaymentReconciliationResponse> records = (await connection.QueryAsync<PaymentReconciliationResponse>(
            new CommandDefinition(
                sql,
                new
                {
                    Status = request.Status.HasValue ? (int?)request.Status.Value : null,
                    Limit = Math.Clamp(request.Limit, 1, 200),
                    Offset = Math.Max(0, request.Offset)
                },
                cancellationToken: cancellationToken))).AsList();

        return records;
    }
}
