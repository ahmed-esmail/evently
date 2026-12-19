using Evently.Common.Application.EventBus;
using MassTransit;

namespace Evently.Common.Infrastructure.EventBus;

public interface IKafkaIntegrationEventProducer
{
    Task ProduceAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
        where T : class, IIntegrationEvent;
}

internal sealed class KafkaIntegrationEventProducer(
    ITopicProducerProvider topicProducerProvider,
    KafkaSettings kafkaSettings) : IKafkaIntegrationEventProducer
{
    public async Task ProduceAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
        where T : class, IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        string topicName = kafkaSettings.GetTopicName<T>();
        Uri topicUri = KafkaTopicNaming.GetTopicUri(topicName);
        ITopicProducer<T> producer = topicProducerProvider.GetProducer<T>(topicUri);

        await producer.Produce(integrationEvent, cancellationToken);
    }
}
