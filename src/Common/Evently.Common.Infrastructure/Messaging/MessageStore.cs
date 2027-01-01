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
    private readonly string _backlogSummary;
    private readonly string _selectDeadLetters;
    private readonly string _replayDeadLetter;
    private readonly string _resolveDeadLetter;

    public MessageStore(string schema, MessageDirection direction)
    {
        ValidateSchema(schema);
        Schema = schema;
        string prefix = direction == MessageDirection.Inbox ? "inbox" : "outbox";
        string messages = $"\"{schema}\".{prefix}_messages";
        string consumers = $"\"{schema}\".{prefix}_message_consumers";
        string messageId = $"{prefix}_message_id";

        _selectBatch = $"""
            SELECT id, content, error
            FROM {messages}
            WHERE processed_on_utc IS NULL
              AND (next_retry_at_utc IS NULL OR next_retry_at_utc <= @UtcNow)
            ORDER BY occurred_on_utc
            LIMIT @BatchSize
            FOR UPDATE SKIP LOCKED
            """;
        _updateMessage = $"""
            UPDATE {messages}
            SET processed_on_utc = @ProcessedOnUtc,
                next_retry_at_utc = @NextRetryAtUtc,
                error = @Error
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
        _backlogSummary = $"""
            SELECT
                COUNT(*) FILTER (WHERE processed_on_utc IS NULL) AS PendingCount,
                COUNT(*) FILTER (WHERE processed_on_utc IS NOT NULL AND error IS NOT NULL AND error LIKE '[dead-lettered%') AS DeadLetterCount,
                MIN(occurred_on_utc) FILTER (WHERE processed_on_utc IS NULL) AS OldestPendingOccurredOnUtc
            FROM {messages}
            """;
        _selectDeadLetters = $"""
            SELECT
                id AS Id,
                type AS Type,
                content::text AS Content,
                occurred_on_utc AS OccurredOnUtc,
                processed_on_utc AS ProcessedOnUtc,
                error AS Error
            FROM {messages}
            WHERE processed_on_utc IS NOT NULL
              AND error IS NOT NULL
              AND error LIKE '[dead-lettered%'
            ORDER BY processed_on_utc DESC, id DESC
            LIMIT @Limit
            OFFSET @Offset
            """;
        _replayDeadLetter = $"""
            UPDATE {messages}
            SET processed_on_utc = NULL,
                next_retry_at_utc = NULL,
                error = NULL
            WHERE id = @Id
              AND processed_on_utc IS NOT NULL
              AND error IS NOT NULL
              AND error LIKE '[dead-lettered%'
            """;
        _resolveDeadLetter = $"""
            UPDATE {messages}
            SET error = @ResolvedError
            WHERE id = @Id
              AND processed_on_utc IS NOT NULL
              AND error IS NOT NULL
              AND error LIKE '[dead-lettered%'
            """;
    }

    public string Schema { get; }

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
        DateTime utcNow,
        CancellationToken cancellationToken) =>
        connection.QueryAsync<PendingMessage>(new CommandDefinition(
            _selectBatch,
            new { BatchSize = batchSize, UtcNow = utcNow },
            transaction,
            cancellationToken: cancellationToken));

    public Task UpdateAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid id,
        MessageRetryPolicy.RetryOutcome outcome,
        CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition(
            _updateMessage,
            new { Id = id, outcome.ProcessedOnUtc, outcome.NextRetryAtUtc, outcome.Error },
            transaction,
            cancellationToken: cancellationToken));

    public async Task<BacklogSummary> GetBacklogSummaryAsync(
        DbConnection connection,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        BacklogRow row = await connection.QuerySingleAsync<BacklogRow>(
            new CommandDefinition(_backlogSummary, cancellationToken: cancellationToken));

        double oldestAgeSeconds = row.OldestPendingOccurredOnUtc.HasValue
            ? Math.Max(0.0, (utcNow - row.OldestPendingOccurredOnUtc.Value).TotalSeconds)
            : 0.0;

        return new BacklogSummary(row.PendingCount, row.DeadLetterCount, oldestAgeSeconds);
    }

    public async Task<IReadOnlyCollection<DeadLetterRow>> GetDeadLettersAsync(
        DbConnection connection,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        IEnumerable<DeadLetterRow> rows = await connection.QueryAsync<DeadLetterRow>(
            new CommandDefinition(
                _selectDeadLetters,
                new { Limit = Math.Clamp(limit, 1, 200), Offset = Math.Max(0, offset) },
                cancellationToken: cancellationToken));

        return rows.AsList();
    }

    public async Task<bool> ReplayDeadLetterAsync(
        DbConnection connection,
        Guid id,
        CancellationToken cancellationToken)
    {
        int updated = await connection.ExecuteAsync(
            new CommandDefinition(_replayDeadLetter, new { Id = id }, cancellationToken: cancellationToken));

        return updated > 0;
    }

    public async Task<bool> ResolveDeadLetterAsync(
        DbConnection connection,
        Guid id,
        string resolutionNote,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        string note = string.IsNullOrWhiteSpace(resolutionNote) ? "manually resolved" : resolutionNote.Trim();
        string resolvedError = $"[resolved at {utcNow:O}] {note}";

        int updated = await connection.ExecuteAsync(
            new CommandDefinition(
                _resolveDeadLetter,
                new { Id = id, ResolvedError = resolvedError },
                cancellationToken: cancellationToken));

        return updated > 0;
    }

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

    internal sealed record BacklogSummary(long PendingCount, long DeadLetterCount, double OldestUnprocessedAgeSeconds);

    internal sealed record DeadLetterRow(
        Guid Id,
        string Type,
        string Content,
        DateTime OccurredOnUtc,
        DateTime ProcessedOnUtc,
        string Error);

    private sealed record BacklogRow(long PendingCount, long DeadLetterCount, DateTime? OldestPendingOccurredOnUtc);
}
