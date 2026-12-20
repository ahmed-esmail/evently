using Dapper;
using Evently.Common.Application.Caching;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.Authentication;
using Evently.Common.Infrastructure.Authorization;
using Evently.Common.Infrastructure.Caching;
using Evently.Common.Infrastructure.Clock;
using Evently.Common.Infrastructure.Data;
using Evently.Common.Infrastructure.EventBus;
using Evently.Common.Infrastructure.Outbox;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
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
        MessageBrokerSettings? messageBrokerSettings = null)
    {
        services.AddAuthenticationInternal();

        services.AddAuthorizationInternal();

        services.TryAddSingleton<IDateTimeProvider, DateTimeProvider>();

        services.TryAddSingleton<IEventBus, EventBus.EventBus>();

        services.TryAddSingleton<InsertOutboxMessagesInterceptor>();

        NpgsqlDataSource npgsqlDataSource = new NpgsqlDataSourceBuilder(databaseConnectionString).Build();
        services.TryAddSingleton(npgsqlDataSource);

        services.TryAddScoped<IDbConnectionFactory, DbConnectionFactory>();

        SqlMapper.AddTypeHandler(new GenericArrayHandler<string>());

        services.AddQuartz(configurator =>
        {
            var scheduler = Guid.NewGuid();
            configurator.ConfigureScheduler(options =>
            {
                options.InstanceId = $"default-id-{scheduler}";
                options.InstanceName = $"default-name-{scheduler}";
            });
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        try
        {
            IConnectionMultiplexer connectionMultiplexer = ConnectionMultiplexer.Connect(redisConnectionString);
            services.AddSingleton(connectionMultiplexer);
            services.AddStackExchangeRedisCache(options =>
                options.ConnectionMultiplexerFactory = () => Task.FromResult(connectionMultiplexer));
        }
        catch
        {
            services.AddDistributedMemoryCache();
        }

        services.TryAddSingleton<ICacheService, CacheService>();

        services.AddMassTransit(configure =>
        {
            foreach (Action<IRegistrationConfigurator> configureConsumers in moduleConfigureConsumers)
            {
                configureConsumers(configure);
            }

            configure.SetKebabCaseEndpointNameFormatter();

            MessageBrokerTransport transport = messageBrokerSettings?.ResolveTransport()
                ?? MessageBrokerTransport.InMemory;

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

                        cfg.ConfigureEndpoints(context);
                    });
                    break;

                case MessageBrokerTransport.AzureServiceBus:
                    configure.UsingAzureServiceBus((context, cfg) =>
                    {
                        cfg.Host(messageBrokerSettings!.AzureServiceBus.ConnectionString);

                        cfg.ConfigureEndpoints(context);
                    });
                    break;

                case MessageBrokerTransport.Kafka:
                    configure.ConfigureKafkaRider(messageBrokerSettings!.Kafka);
                    break;

                default:
                    configure.UsingInMemory((context, cfg) =>
                    {
                        cfg.ConfigureEndpoints(context);
                    });
                    break;
            }
        });

        if (messageBrokerSettings?.ResolveTransport() == MessageBrokerTransport.Kafka)
        {
            services.AddKafkaIntegrationEventProducer(messageBrokerSettings.Kafka);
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
                    .AddRedisInstrumentation()
                    .AddNpgsql()
                    .AddSource(MassTransit.Logging.DiagnosticHeaders.DefaultListenerName);

                tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(serviceName)
                    .AddMeter("Npgsql");

                metrics.AddOtlpExporter();
            });

        return services;
    }
}
