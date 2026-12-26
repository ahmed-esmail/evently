using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.Messaging;
using Evently.Modules.Attendance.Infrastructure.Database;

namespace Evently.Modules.Attendance.Infrastructure.Inbox;

internal sealed class IntegrationEventConsumer<TIntegrationEvent>(IDbConnectionFactory dbConnectionFactory)
    : InboxConsumer<TIntegrationEvent>(dbConnectionFactory, Schemas.Attendance)
    where TIntegrationEvent : IntegrationEvent;
