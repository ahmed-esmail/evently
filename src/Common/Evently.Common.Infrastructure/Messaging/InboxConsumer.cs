using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Serialization;
using MassTransit;
using Newtonsoft.Json;

namespace Evently.Common.Infrastructure.Messaging;

public abstract class InboxConsumer<TIntegrationEvent> : IConsumer<TIntegrationEvent>
    where TIntegrationEvent : IntegrationEvent
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly string _insertMessage;

    protected InboxConsumer(IDbConnectionFactory connectionFactory, string schema)
    {
        MessageStore.ValidateSchema(schema);
        _connectionFactory = connectionFactory;
        _insertMessage = $"""
            INSERT INTO "{schema}".inbox_messages (id, type, content, occurred_on_utc)
            VALUES (@Id, @Type, @Content::jsonb, @OccurredOnUtc)
            ON CONFLICT (id) DO NOTHING
            """;
    }

    public async Task Consume(ConsumeContext<TIntegrationEvent> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        TIntegrationEvent integrationEvent = context.Message;
        var message = new InboxMessage
        {
            Id = integrationEvent.Id,
            Type = integrationEvent.GetType().Name,
            Content = JsonConvert.SerializeObject(integrationEvent, SerializerSettings.Instance),
            OccurredOnUtc = integrationEvent.OccurredOnUtc
        };

        await using DbConnection connection = await _connectionFactory.OpenConnectionAsync();
        await connection.ExecuteAsync(
            new CommandDefinition(_insertMessage, message, cancellationToken: context.CancellationToken));
    }
}
