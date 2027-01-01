using Dapper;
using Evently.Common.Application.Caching;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Application.Idempotency;
using Evently.Common.Infrastructure.Authentication;
using Evently.Common.Infrastructure.Authorization;
using Evently.Common.Infrastructure.Caching;
using Evently.Common.Infrastructure.Clock;
using Evently.Common.Infrastructure.Data;
using Evently.Common.Infrastructure.Diagnostics;
using Evently.Common.Infrastructure.EventBus;
using Evently.Common.Infrastructure.Idempotency;
using Evently.Common.Infrastructure.MultiTenancy;
using Evently.Common.Infrastructure.Outbox;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Quartz;
using StackExchange.Redis;

namespace Evently.Common.Infrastructure;

public static class InfrastructureConfiguration
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string serviceName,
        Action<IRegistrationConfigurator>[] moduleConfigureConsumers,
        string databaseConnectionString,
        string redisConnectionString,
        MessageBrokerSettings? messageBrokerSettings = null,
        Action<IRiderRegistrationConfigurator>[]? moduleConfigureRiders = null,
        Action<IRiderRegistrationContext, IKafkaFactoryConfigurator>[]? moduleConfigureKafkaEndpoints = null)
    {
        services.AddAuthenticationInternal();

        services.AddAuthorizationInternal();

        services.TryAddSingleton<IDateTimeProvider, DateTimeProvider>();

        MessageBrokerTransport transport = messageBrokerSettings?.ResolveTransport()
            ?? MessageBrokerTransport.InMemory;

        services.TryAddSingleton<IEventBus>(sp => new EventBus.EventBus(
            sp.GetRequiredService<IBus>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            transport));

        services.TryAddSingleton<InsertOutboxMessagesInterceptor>();

        NpgsqlDataSource npgsqlDataSource = new NpgsqlDataSourceBuilder(databaseConnectionString).Build();
        services.TryAddSingleton(npgsqlDataSource);

        services.TryAddScoped<IDbConnectionFactory, DbConnectionFactory>();
        services.TryAddScoped<IIdempotencyContext, IdempotencyContext>();
        services.TryAddScoped<PostgresIdempotencyStore>();
        services.TryAddScoped<IIdempotencyStore>(sp => sp.GetRequiredService<PostgresIdempotencyStore>());

        SqlMapper.AddTypeHandler(new GenericArrayHandler<string>());

        services.AddQuartz(configurator =>
        {
            var scheduler = Guid.NewGuid();
            configurator.ConfigureScheduler(options =>
            {
                options.InstanceId = $"default-id-{scheduler}";
                options.InstanceName = $"default-name-{scheduler}";
            });

            configurator
                .AddJob<CleanupExpiredIdempotencyRecordsJob>(job =>
                    job.WithIdentity(CleanupExpiredIdempotencyRecordsJob.JobName))
                .AddTrigger(trigger =>
                    trigger.ForJob(CleanupExpiredIdempotencyRecordsJob.JobName)
                        .WithSimpleSchedule(schedule => schedule
                            .WithInterval(TimeSpan.FromMinutes(15))
                            .RepeatForever()));
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        bool redisConnected = false;
        try
        {
            var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
            redisOptions.AbortOnConnectFail = false;

            IConnectionMultiplexer connectionMultiplexer = ConnectionMultiplexer.Connect(redisOptions);
            services.AddSingleton(connectionMultiplexer);
            services.AddStackExchangeRedisCache(options =>
                options.ConnectionMultiplexerFactory = () => Task.FromResult(connectionMultiplexer));
            redisConnected = true;
        }
        catch
        {
            services.AddDistributedMemoryCache();
        }

        services.TryAddSingleton<ICacheService, CacheService>();

        services.AddMassTransit(configure =>
        {
            configure.AddDelayedMessageScheduler();

            foreach (Action<IRegistrationConfigurator> configureConsumers in moduleConfigureConsumers)
            {
                configureConsumers(configure);
            }

            configure.SetKebabCaseEndpointNameFormatter();

            switch (transport)
            {
                case MessageBrokerTransport.RabbitMq:
                    configure.UsingRabbitMq((context, cfg) =>
                    {
                        cfg.Host(new Uri(messageBrokerSettings!.RabbitMq.Host), host =>
                        {
                            host.Username(messageBrokerSettings.RabbitMq.Username);
                            host.Password(messageBrokerSettings.RabbitMq.Password);
                        });

                        ConfigureBusResilienceAndFilters(cfg, context);
                        cfg.ConfigureEndpoints(context);
                    });
                    break;

                case MessageBrokerTransport.AzureServiceBus:
                    configure.UsingAzureServiceBus((context, cfg) =>
                    {
                        cfg.Host(messageBrokerSettings!.AzureServiceBus.ConnectionString);

                        ConfigureBusResilienceAndFilters(cfg, context);
                        cfg.ConfigureEndpoints(context);
                    });
                    break;

                case MessageBrokerTransport.Kafka:
                    configure.ConfigureKafkaRider(
                        messageBrokerSettings!.Kafka,
                        moduleConfigureRiders,
                        moduleConfigureKafkaEndpoints);
                    break;

                default:
                    configure.UsingInMemory((context, cfg) =>
                    {
                        ConfigureBusResilienceAndFilters(cfg, context);
                        cfg.ConfigureEndpoints(context);
                    });
                    break;
            }
        });

        if (transport == MessageBrokerTransport.Kafka)
        {
            services.AddKafkaIntegrationEventProducer(messageBrokerSettings!.Kafka);
        }

        services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddNpgsql()
                    .AddSource(MassTransit.Logging.DiagnosticHeaders.DefaultListenerName);

                if (redisConnected)
                {
                    tracing.AddRedisInstrumentation();
                }

                tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(serviceName)
                    .AddMeter(EventlyMetrics.MeterName)
                    .AddMeter("Evently.Idempotency")
                    .AddMeter("Evently.Ticketing")
                    .AddMeter("Evently.Events")
                    .AddMeter("Evently.Attendance")
                    .AddMeter("MassTransit")
                    .AddMeter("Microsoft.AspNetCore.RateLimiting")
                    .AddMeter("Npgsql");

                metrics.AddOtlpExporter();
            })
            .WithLogging(logging =>
            {
                logging.AddOtlpExporter();
            });

        return services;
    }

    private static void ConfigureBusResilienceAndFilters(
        IBusFactoryConfigurator configurator,
        IBusRegistrationContext context)
    {
        configurator.UseDelayedMessageScheduler();

        configurator.UseMessageRetry(retry => retry.Exponential(
            retryLimit: 3,
            minInterval: TimeSpan.FromMilliseconds(200),
            maxInterval: TimeSpan.FromSeconds(5),
            intervalDelta: TimeSpan.FromMilliseconds(200)));

        configurator.UsePublishFilter(typeof(TenantPublishFilter<>), context);
        configurator.UseSendFilter(typeof(TenantSendFilter<>), context);
        configurator.UseConsumeFilter(typeof(TenantConsumeFilter<>), context);
    }
}
