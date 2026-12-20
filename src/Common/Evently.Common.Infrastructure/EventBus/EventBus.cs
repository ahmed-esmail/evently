using System.Collections.Concurrent;
using System.Reflection;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.Diagnostics;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Common.Infrastructure.EventBus;

internal sealed class EventBus(
    IBus bus,
    IServiceScopeFactory serviceScopeFactory,
    MessageBrokerTransport transport = MessageBrokerTransport.InMemory) : IEventBus
{
    private static readonly MethodInfo ProduceAsyncMethod = typeof(IKafkaIntegrationEventProducer)
        .GetMethod(nameof(IKafkaIntegrationEventProducer.ProduceAsync))!;

    private static readonly ConcurrentDictionary<Type, MethodInfo> ClosedProduceMethods = new();

    public async Task PublishAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
        where T : IIntegrationEvent
    {
        await bus.Publish(integrationEvent, cancellationToken);

        if (transport == MessageBrokerTransport.Kafka)
        {
            await TryProduceToKafkaAsync(integrationEvent, cancellationToken);
        }

        EventlyMetrics.RecordIntegrationEventPublished(typeof(T).Name, transport.ToString());
    }

    private async Task TryProduceToKafkaAsync<T>(T integrationEvent, CancellationToken cancellationToken)
        where T : IIntegrationEvent
    {
        Type eventType = integrationEvent.GetType();
        if (eventType.IsValueType)
        {
            return;
        }

        using IServiceScope scope = serviceScopeFactory.CreateScope();
        IKafkaIntegrationEventProducer? kafkaProducer = scope.ServiceProvider
            .GetService<IKafkaIntegrationEventProducer>();

        if (kafkaProducer is null)
        {
            return;
        }

        MethodInfo closedMethod = ClosedProduceMethods.GetOrAdd(
            eventType,
            static type => ProduceAsyncMethod.MakeGenericMethod(type));

        if (closedMethod.Invoke(kafkaProducer, [integrationEvent, cancellationToken]) is Task produceTask)
        {
            await produceTask;
        }
    }
}
