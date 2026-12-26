using Evently.Common.Infrastructure.Messaging;
using Evently.Common.Infrastructure.MultiTenancy;
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Presentation.Endpoints;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.Infrastructure.Database;
using Evently.Modules.Audit.Infrastructure.Inbox;
using Evently.Modules.Audit.Infrastructure.Projections;
using Evently.Modules.Audit.Infrastructure.Streams;
using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Ticketing.IntegrationEvents;
using Evently.Modules.Users.IntegrationEvents;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.Audit.Infrastructure;

public static class AuditModule
{
    public static IServiceCollection AddAuditModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddModuleMessaging(
            configuration.GetSection("Audit"),
            Schemas.Audit,
            Application.AssemblyReference.Assembly,
            Presentation.AssemblyReference.Assembly);

        services.AddInfrastructure(configuration);

        services.AddEndpoints(Presentation.AssemblyReference.Assembly);

        return services;
    }

    public static void ConfigureConsumers(IRegistrationConfigurator registrationConfigurator)
    {
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<UserRegisteredIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<UserProfileUpdatedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<EventPublishedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<EventRescheduledIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<EventCanceledIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<EventCancellationCompletedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<OrderCreatedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<TicketIssuedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<TicketArchivedIntegrationEvent>>();
    }

    private static void AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AuditDbContext>((sp, options) =>
            options
                .UseNpgsql(
                    configuration.GetConnectionString("Database"),
                    npgsqlOptions => npgsqlOptions
                        .MigrationsHistoryTable(HistoryRepository.DefaultTableName, Schemas.Audit))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<InsertOutboxMessagesInterceptor>())
                .AddTenantInterceptors(sp));

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AuditDbContext>());

        services.AddScoped<IAuditEventStore, AuditEventStore>();
        services.AddScoped<IAuditProjectionRepository, AuditProjectionRepository>();
    }
}
