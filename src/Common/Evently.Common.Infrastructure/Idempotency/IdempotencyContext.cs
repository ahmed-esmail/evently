using Evently.Common.Application.Idempotency;

namespace Evently.Common.Infrastructure.Idempotency;

internal sealed class IdempotencyContext : IIdempotencyContext
{
    public Guid? IdempotencyKey { get; private set; }

    public void SetIdempotencyKey(Guid idempotencyKey)
    {
        if (idempotencyKey != Guid.Empty)
        {
            IdempotencyKey = idempotencyKey;
        }
    }
}
