using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Infrastructure.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;

namespace Evently.Common.Infrastructure.Messaging;

internal static class MessageDispatcher
{
    public static async Task DispatchAsync(
        MessageQueue queue,
        string content,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        IDbConnectionFactory connectionFactory = services.GetRequiredService<IDbConnectionFactory>();

        if (queue.Direction == MessageDirection.Inbox)
        {
            IIntegrationEvent integrationEvent = Deserialize<IIntegrationEvent>(content);
            IEnumerable<IIntegrationEventHandler> handlers = IntegrationEventHandlersFactory.GetHandlers(
                integrationEvent.GetType(), services, queue.HandlerAssembly);

            foreach (IIntegrationEventHandler handler in handlers)
            {
                await queue.Store.RunHandlerAsync(
                    connectionFactory, integrationEvent.Id, handler.GetType().Name,
                    () => handler.Handle(integrationEvent, cancellationToken), cancellationToken);
            }
        }
        else
        {
            IDomainEvent domainEvent = Deserialize<IDomainEvent>(content);
            IEnumerable<IDomainEventHandler> handlers = DomainEventHandlersFactory.GetHandlers(
                domainEvent.GetType(), services, queue.HandlerAssembly);

            foreach (IDomainEventHandler handler in handlers)
            {
                await queue.Store.RunHandlerAsync(
                    connectionFactory, domainEvent.Id, handler.GetType().Name,
                    () => handler.Handle(domainEvent, cancellationToken), cancellationToken);
            }
        }
    }

    private static T Deserialize<T>(string content) where T : class =>
        JsonConvert.DeserializeObject<T>(content, SerializerSettings.Instance)
        ?? throw new JsonSerializationException("Message content cannot be null.");
}
