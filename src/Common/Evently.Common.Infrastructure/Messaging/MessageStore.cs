using System.Data.Common;
using System.Text.RegularExpressions;
using Dapper;
using Evently.Common.Infrastructure.Outbox;

namespace Evently.Common.Infrastructure.Messaging;

internal sealed partial class MessageStore
{
    private readonly string _selectBatch;
    private readonly string _updateMessage;

    public MessageStore(string schema, MessageDirection direction)
    {
        ValidateSchema(schema);
        string prefix = direction == MessageDirection.Inbox ? "inbox" : "outbox";
        string messages = $"\"{schema}\".{prefix}_messages";

        _selectBatch = $"""
            SELECT id, content, error
            FROM {messages}
            WHERE processed_on_utc IS NULL
            ORDER BY occurred_on_utc
            LIMIT @BatchSize
            FOR UPDATE SKIP LOCKED
            """;
        _updateMessage = $"""
            UPDATE {messages}
            SET processed_on_utc = @ProcessedOnUtc, error = @Error
            WHERE id = @Id
            """;
    }

    internal static void ValidateSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        if (!SchemaIdentifier().IsMatch(schema))
        {
            throw new ArgumentException("Invalid messaging schema name.", nameof(schema));
        }
    }

    [GeneratedRegex(@"\A[a-z_][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SchemaIdentifier();

    public Task<IEnumerable<PendingMessage>> GetBatchAsync(
        DbConnection connection,
        DbTransaction transaction,
        int batchSize,
        CancellationToken cancellationToken) =>
        connection.QueryAsync<PendingMessage>(new CommandDefinition(
            _selectBatch, new { BatchSize = batchSize }, transaction, cancellationToken: cancellationToken));

    public Task UpdateAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid id,
        MessageRetryPolicy.RetryOutcome outcome,
        CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition(
            _updateMessage, new { Id = id, outcome.ProcessedOnUtc, outcome.Error }, transaction,
            cancellationToken: cancellationToken));

    internal sealed record PendingMessage(Guid Id, string Content, string? Error);
}
