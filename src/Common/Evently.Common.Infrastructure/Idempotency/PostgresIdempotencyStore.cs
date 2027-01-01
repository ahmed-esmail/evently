using System.Collections.Concurrent;
using System.Data.Common;
using Dapper;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Idempotency;

namespace Evently.Common.Infrastructure.Idempotency;

public sealed class PostgresIdempotencyStore(
    IDbConnectionFactory dbConnectionFactory,
    IDateTimeProvider clock) : IIdempotencyStore
{
    private const long SchemaInitLockKey = 7_842_913_401L;

    private static readonly ConcurrentDictionary<string, bool> InitializedDatabases = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim InitGate = new(1, 1);

    private const string CreateTableSql = """
        SELECT pg_advisory_xact_lock(@LockKey);

        CREATE TABLE IF NOT EXISTS public.idempotency_requests (
            key TEXT PRIMARY KEY,
            request_hash TEXT NOT NULL,
            status TEXT NOT NULL,
            status_code INTEGER NULL,
            response_json TEXT NULL,
            content_type TEXT NULL,
            location TEXT NULL,
            created_at_utc TIMESTAMPTZ NOT NULL,
            lease_expires_at_utc TIMESTAMPTZ NOT NULL,
            expires_at_utc TIMESTAMPTZ NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_idempotency_requests_expires_at_utc
            ON public.idempotency_requests (expires_at_utc);
        """;

    private const string TryAcquireSql = """
        INSERT INTO public.idempotency_requests (
            key,
            request_hash,
            status,
            created_at_utc,
            lease_expires_at_utc,
            expires_at_utc)
        VALUES (
            @Key,
            @RequestHash,
            'in_progress',
            @UtcNow,
            @LeaseExpiresAtUtc,
            @LeaseExpiresAtUtc)
        ON CONFLICT (key) DO UPDATE
        SET request_hash = EXCLUDED.request_hash,
            status = 'in_progress',
            status_code = NULL,
            response_json = NULL,
            content_type = NULL,
            location = NULL,
            created_at_utc = EXCLUDED.created_at_utc,
            lease_expires_at_utc = EXCLUDED.lease_expires_at_utc,
            expires_at_utc = EXCLUDED.expires_at_utc
        WHERE (public.idempotency_requests.status = 'in_progress'
               AND public.idempotency_requests.lease_expires_at_utc <= @UtcNow)
           OR public.idempotency_requests.expires_at_utc <= @UtcNow
        RETURNING key;
        """;

    private const string GetExistingSql = """
        SELECT
            request_hash AS RequestHash,
            status AS Status,
            status_code AS StatusCode,
            response_json AS ResponseJson,
            content_type AS ContentType,
            location AS Location,
            expires_at_utc AS ExpiresAtUtc
        FROM public.idempotency_requests
        WHERE key = @Key;
        """;

    private const string CompleteSql = """
        UPDATE public.idempotency_requests
        SET status = 'completed',
            status_code = @StatusCode,
            response_json = @ResponseJson,
            content_type = @ContentType,
            location = @Location,
            request_hash = @RequestHash,
            expires_at_utc = @ExpiresAtUtc
        WHERE key = @Key;
        """;

    private const string ReleaseSql = """
        DELETE FROM public.idempotency_requests
        WHERE key = @Key AND status = 'in_progress';
        """;

    private const string CleanupExpiredSql = """
        DELETE FROM public.idempotency_requests
        WHERE key IN (
            SELECT key
            FROM public.idempotency_requests
            WHERE expires_at_utc <= @UtcNow
            ORDER BY expires_at_utc
            LIMIT @BatchSize
        );
        """;

    public async Task<IdempotencyAcquireResult> TryAcquireAsync(
        IdempotencyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        await EnsureInitializedAsync(connection, cancellationToken);

        DateTime utcNow = clock.UtcNow;
        DateTime leaseExpiresAtUtc = utcNow.Add(request.LeaseDuration);

        string? acquiredKey = await connection.QuerySingleOrDefaultAsync<string>(
            new CommandDefinition(
                TryAcquireSql,
                new
                {
                    request.Key,
                    request.RequestHash,
                    UtcNow = utcNow,
                    LeaseExpiresAtUtc = leaseExpiresAtUtc
                },
                cancellationToken: cancellationToken));

        if (acquiredKey is not null)
        {
            return IdempotencyAcquireResult.Acquired();
        }

        ExistingRow? existing = await connection.QuerySingleOrDefaultAsync<ExistingRow>(
            new CommandDefinition(
                GetExistingSql,
                new { request.Key },
                cancellationToken: cancellationToken));

        if (existing is null)
        {
            return IdempotencyAcquireResult.InProgress();
        }

        if (!string.IsNullOrEmpty(existing.RequestHash) &&
            !string.Equals(existing.RequestHash, request.RequestHash, StringComparison.Ordinal))
        {
            return IdempotencyAcquireResult.PayloadMismatch();
        }

        if (string.Equals(existing.Status, "completed", StringComparison.Ordinal) &&
            existing.StatusCode.HasValue &&
            existing.ExpiresAtUtc > utcNow)
        {
            var record = new IdempotencyRecord(
                existing.StatusCode.Value,
                existing.ResponseJson,
                existing.ContentType,
                existing.RequestHash,
                existing.Location);

            return IdempotencyAcquireResult.Completed(record);
        }

        return IdempotencyAcquireResult.InProgress();
    }

    public async Task CompleteAsync(
        string key,
        IdempotencyRecord record,
        TimeSpan expiration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(record);

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        await EnsureInitializedAsync(connection, cancellationToken);

        DateTime expiresAtUtc = clock.UtcNow.Add(expiration);

        await connection.ExecuteAsync(
            new CommandDefinition(
                CompleteSql,
                new
                {
                    Key = key,
                    record.StatusCode,
                    record.ResponseJson,
                    record.ContentType,
                    record.Location,
                    record.RequestHash,
                    ExpiresAtUtc = expiresAtUtc
                },
                cancellationToken: cancellationToken));
    }

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        await EnsureInitializedAsync(connection, cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                ReleaseSql,
                new { Key = key },
                cancellationToken: cancellationToken));
    }

    public async Task<int> CleanupExpiredAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        await EnsureInitializedAsync(connection, cancellationToken);

        return await connection.ExecuteAsync(
            new CommandDefinition(
                CleanupExpiredSql,
                new { clock.UtcNow, BatchSize = Math.Clamp(batchSize, 1, 5000) },
                cancellationToken: cancellationToken));
    }

    private static async Task EnsureInitializedAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        string dbKey = $"{connection.DataSource}|{connection.Database}";
        if (InitializedDatabases.ContainsKey(dbKey))
        {
            return;
        }

        await InitGate.WaitAsync(cancellationToken);
        try
        {
            if (InitializedDatabases.ContainsKey(dbKey))
            {
                return;
            }

            await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(
                new CommandDefinition(
                    CreateTableSql,
                    new { LockKey = SchemaInitLockKey },
                    transaction,
                    cancellationToken: cancellationToken));
            await transaction.CommitAsync(cancellationToken);

            InitializedDatabases.TryAdd(dbKey, true);
        }
        finally
        {
            InitGate.Release();
        }
    }

    private sealed record ExistingRow(
        string RequestHash,
        string Status,
        int? StatusCode,
        string? ResponseJson,
        string? ContentType,
        string? Location,
        DateTime ExpiresAtUtc);
}
