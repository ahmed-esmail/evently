namespace Evently.Common.Infrastructure.Messaging;

internal sealed class MessageOptions
{
    public int IntervalInSeconds { get; init; }

    public int BatchSize { get; init; }
}
