namespace Evently.Common.Application.Idempotency;

public interface IIdempotencyContext
{
    Guid? IdempotencyKey { get; }

    void SetIdempotencyKey(Guid idempotencyKey);
}
