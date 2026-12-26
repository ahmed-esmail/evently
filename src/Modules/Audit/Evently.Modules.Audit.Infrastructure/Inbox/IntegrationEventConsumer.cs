using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.Messaging;
using Evently.Modules.Audit.Infrastructure.Database;

namespace Evently.Modules.Audit.Infrastructure.Inbox;

internal sealed class IntegrationEventConsumer<TIntegrationEvent>(IDbConnectionFactory dbConnectionFactory)
    : InboxConsumer<TIntegrationEvent>(dbConnectionFactory, Schemas.Audit)
    where TIntegrationEvent : IntegrationEvent;
