using Evently.Common.Infrastructure.Outbox;

namespace Evently.Common.Infrastructure.Messaging;

internal sealed class MessageOptions
{
    public int IntervalInSeconds { get; init; }

    public int BatchSize { get; init; }

    public int MaxRetryAttempts { get; init; } = MessageRetryPolicy.DefaultMaxRetryAttempts;

    public int BaseRetryDelaySeconds { get; init; } = MessageRetryPolicy.DefaultBaseDelaySeconds;

    public int MaxRetryDelaySeconds { get; init; } = MessageRetryPolicy.DefaultMaxDelaySeconds;
}
