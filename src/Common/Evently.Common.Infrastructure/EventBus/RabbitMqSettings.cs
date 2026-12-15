namespace Evently.Common.Infrastructure.EventBus;

public sealed class RabbitMqSettings
{
    public string Host { get; init; } = string.Empty;

    public string Username { get; init; } = "guest";

    public string Password { get; init; } = "guest";
}
