namespace Evently.Common.Application.Idempotency;

public enum IdempotencyAcquireStatus
{
    Acquired = 0,
    Completed = 1,
    InProgress = 2,
    PayloadMismatch = 3
}

public sealed record IdempotencyRequest(
    string Key,
    string RequestHash,
    TimeSpan LeaseDuration);

public sealed record IdempotencyRecord(
    int StatusCode,
    string? ResponseJson,
    string? ContentType,
    string RequestHash,
    string? Location = null);

public sealed record IdempotencyAcquireResult(
    IdempotencyAcquireStatus Status,
    IdempotencyRecord? Record = null)
{
    public static IdempotencyAcquireResult Acquired() => new(IdempotencyAcquireStatus.Acquired);

    public static IdempotencyAcquireResult Completed(IdempotencyRecord record) =>
        new(IdempotencyAcquireStatus.Completed, record);

    public static IdempotencyAcquireResult InProgress() => new(IdempotencyAcquireStatus.InProgress);

    public static IdempotencyAcquireResult PayloadMismatch() => new(IdempotencyAcquireStatus.PayloadMismatch);
}
