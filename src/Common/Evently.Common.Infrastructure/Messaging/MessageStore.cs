using System.Data.Common;
using System.Text.RegularExpressions;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Infrastructure.Outbox;

namespace Evently.Common.Infrastructure.Messaging;

internal sealed partial class MessageStore
{
    private readonly string _selectBatch;
    private readonly string _updateMessage;
    private readonly string _consumerExists;
    private readonly string _insertConsumer;

    public MessageStore(string schema, MessageDirection direction)
    {
        ValidateSchema(schema);
        string prefix = direction == MessageDirection.Inbox ? "inbox" : "outbox";
        string messages = $"\"{schema}\".{prefix}_messages";
        string consumers = $"\"{schema}\".{prefix}_message_consumers";
        string messageId = $"{prefix}_message_id";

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
        _consumerExists = $"""
            SELECT EXISTS (
                SELECT 1 FROM {consumers}
                WHERE {messageId} = @Id AND name = @Name
            )
            """;
        _insertConsumer = $"""
            INSERT INTO {consumers} ({messageId}, name)
            VALUES (@Id, @Name)
            ON CONFLICT ({messageId}, name) DO NOTHING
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

    public async Task RunHandlerAsync(
        IDbConnectionFactory connectionFactory,
        Guid id,
        string name,
        Func<Task> handle,
        CancellationToken cancellationToken)
    {
        // Successful handlers must stay recorded even if a later handler fails or the batch rolls back.
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();
        var consumer = new { Id = id, Name = name };
        if (await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(_consumerExists, consumer, cancellationToken: cancellationToken)))
        {
            return;
        }

        await handle();

        // Once the handler has returned, finish its marker even if Quartz is shutting down.
        await connection.ExecuteAsync(
            new CommandDefinition(_insertConsumer, consumer, cancellationToken: CancellationToken.None));
    }

    internal sealed record PendingMessage(Guid Id, string Content, string? Error);
}
