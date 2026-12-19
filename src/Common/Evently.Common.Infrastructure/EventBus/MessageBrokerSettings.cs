namespace Evently.Common.Infrastructure.EventBus;

public enum MessageBrokerTransport
{
    InMemory = 0,
    RabbitMq = 1,
    AzureServiceBus = 2,
    Kafka = 3
}

public sealed class MessageBrokerSettings
{
    public const string SectionName = "MessageBroker";

    public string Transport { get; init; } = "InMemory";

    public RabbitMqSettings RabbitMq { get; init; } = new();

    public AzureServiceBusSettings AzureServiceBus { get; init; } = new();

    public KafkaSettings Kafka { get; init; } = new();

    public MessageBrokerTransport ResolveTransport()
    {
        if (string.Equals(Transport, "RabbitMQ", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(RabbitMq.Host))
        {
            return MessageBrokerTransport.RabbitMq;
        }

        if (string.Equals(Transport, "AzureServiceBus", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(AzureServiceBus.ConnectionString))
        {
            return MessageBrokerTransport.AzureServiceBus;
        }

        if (string.Equals(Transport, "Kafka", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(Kafka.BootstrapServers))
        {
            return MessageBrokerTransport.Kafka;
        }

        return MessageBrokerTransport.InMemory;
    }
}
