using Evently.Common.Application.Caching;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.Messaging;
using Evently.Common.Infrastructure.MultiTenancy;
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Presentation.Endpoints;
using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Ticketing.Application.Abstractions.Authentication;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.Domain.Tickets;
using Evently.Modules.Ticketing.Infrastructure.Authentication;
using Evently.Modules.Ticketing.Infrastructure.Carts;
using Evently.Modules.Ticketing.Infrastructure.Customers;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Evently.Modules.Ticketing.Infrastructure.Events;
using Evently.Modules.Ticketing.Infrastructure.Inbox;
using Evently.Modules.Ticketing.Infrastructure.Orders;
using Evently.Modules.Ticketing.Infrastructure.Payments;
using Evently.Modules.Ticketing.Infrastructure.Reservations;
using Evently.Modules.Ticketing.Infrastructure.Tickets;
using Evently.Modules.Users.IntegrationEvents;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quartz;
using StackExchange.Redis;

namespace Evently.Modules.Ticketing.Infrastructure;

public static class TicketingModule
{
    public static IServiceCollection AddTicketingModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleMessaging(
            configuration.GetSection("Ticketing"),
            Schemas.Ticketing,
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
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<TicketTypePriceChangedIntegrationEvent>>();
        registrationConfigurator.AddConsumer<IntegrationEventConsumer<EventCancellationStartedIntegrationEvent>>();
    }

    private static void AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<TicketingDbContext>((sp, options) =>
            options
                .UseNpgsql(
                    configuration.GetConnectionString("Database"),
                    npgsqlOptions => npgsqlOptions
                        .MigrationsHistoryTable(HistoryRepository.DefaultTableName, Schemas.Ticketing))
                .AddInterceptors(sp.GetRequiredService<InsertOutboxMessagesInterceptor>())
                .AddTenantInterceptors(sp)
                .UseSnakeCaseNamingConvention());

        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<ITicketTypeRepository, TicketTypeRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ITicketRepository, TicketRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ITicketReservationRepository, TicketReservationRepository>();
        services.AddScoped<IPaymentReconciliationRepository, PaymentReconciliationRepository>();

        services.Configure<ReservationOptions>(configuration.GetSection(ReservationOptions.SectionName));

        services.ConfigureAllQuartzSchedulers(builder =>
        {
            builder
                .AddJob<ReleaseExpiredReservationsJob>(job =>
                    job.WithIdentity(ReleaseExpiredReservationsJob.JobName))
                .AddTrigger((provider, trigger) =>
                {
                    ReservationOptions options = provider.GetRequiredService<IOptions<ReservationOptions>>().Value;
                    trigger.ForJob(ReleaseExpiredReservationsJob.JobName)
                        .WithSimpleSchedule(schedule => schedule
                            .WithInterval(TimeSpan.FromSeconds(Math.Max(5, options.CleanupIntervalInSeconds)))
                            .RepeatForever());
                });

            builder
                .AddJob<ReconcilePaymentsJob>(job =>
                    job.WithIdentity(ReconcilePaymentsJob.JobName))
                .AddTrigger((provider, trigger) =>
                {
                    ReservationOptions options = provider.GetRequiredService<IOptions<ReservationOptions>>().Value;
                    trigger.ForJob(ReconcilePaymentsJob.JobName)
                        .WithSimpleSchedule(schedule => schedule
                            .WithInterval(TimeSpan.FromSeconds(Math.Max(5, options.ReconciliationIntervalInSeconds)))
                            .RepeatForever());
                });
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TicketingDbContext>());

        services.AddSingleton<CartService>(sp =>
        {
            ICacheService cacheService = sp.GetRequiredService<ICacheService>();
            IConnectionMultiplexer? redis = sp.GetService<IConnectionMultiplexer>();
            ITenantContext? tenantContext = sp.GetService<ITenantContext>();
            ICartStore? cartStore = redis is not null ? new RedisCartStore(redis, tenantContext) : null;
            return new CartService(cacheService, cartStore);
        });
        services.AddSingleton<IPaymentService, PaymentService>();

        services.AddScoped<ICustomerContext, CustomerContext>();
    }
}
