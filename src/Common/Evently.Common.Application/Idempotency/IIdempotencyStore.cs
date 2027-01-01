namespace Evently.Common.Application.Idempotency;

public interface IIdempotencyStore
{
    Task<IdempotencyAcquireResult> TryAcquireAsync(
        IdempotencyRequest request,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(
        string key,
        IdempotencyRecord record,
        TimeSpan expiration,
        CancellationToken cancellationToken = default);

    Task ReleaseAsync(
        string key,
        CancellationToken cancellationToken = default);
}
