using Confluent.Kafka;
using Evently.Common.Application.EventBus;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Evently.Common.Infrastructure.EventBus;

public static class KafkaRiderExtensions
{
    public static void ConfigureKafkaRider(
        this IBusRegistrationConfigurator configure,
        KafkaSettings settings,
        Action<IRiderRegistrationConfigurator>[]? moduleConfigureRiders = null,
        Action<IRiderRegistrationContext, IKafkaFactoryConfigurator>[]? moduleConfigureKafkaEndpoints = null)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(settings);

        settings.Validate();

        configure.UsingInMemory((context, cfg) =>
        {
            cfg.ConfigureEndpoints(context);
        });

        configure.AddRider(rider =>
        {
            if (moduleConfigureRiders is not null)
            {
                foreach (Action<IRiderRegistrationConfigurator> configureRider in moduleConfigureRiders)
                {
                    configureRider(rider);
                }
            }

            ClientConfig clientConfig = BuildClientConfig(settings);

            rider.UsingKafka(clientConfig, (context, k) =>
            {
                k.Host(settings.BootstrapServers, host =>
                {
                    ConfigureHostSecurity(host, settings);
                });

                if (moduleConfigureKafkaEndpoints is not null)
                {
                    foreach (Action<IRiderRegistrationContext, IKafkaFactoryConfigurator> configureEndpoint in moduleConfigureKafkaEndpoints)
                    {
                        configureEndpoint(context, k);
                    }
                }
            });
        });
    }

    public static IServiceCollection AddKafkaIntegrationEventProducer(
        this IServiceCollection services,
        KafkaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        settings.Validate();

        services.TryAddSingleton(settings);
        services.TryAddScoped<IKafkaIntegrationEventProducer, KafkaIntegrationEventProducer>();

        return services;
    }

    public static void AddKafkaProducer<TEvent>(
        this IRiderRegistrationConfigurator rider,
        KafkaSettings settings)
        where TEvent : class, IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(rider);
        ArgumentNullException.ThrowIfNull(settings);

        string topicName = settings.GetTopicName<TEvent>();
        rider.AddProducer<TEvent>(topicName);
    }

    public static void ConfigureKafkaTopicEndpoint<TEvent, TConsumer>(
        this IKafkaFactoryConfigurator configurator,
        IRiderRegistrationContext context,
        KafkaSettings settings,
        Action<IKafkaTopicReceiveEndpointConfigurator>? configure = null)
        where TEvent : class, IIntegrationEvent
        where TConsumer : class, IConsumer<TEvent>
    {
        ArgumentNullException.ThrowIfNull(configurator);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);

        string topicName = settings.GetTopicName<TEvent>();

        configurator.TopicEndpoint<TEvent>(topicName, settings.ConsumerGroupId, endpoint =>
        {
            endpoint.AutoOffsetReset = settings.ParseAutoOffsetReset();

            if (settings.AllowAutoCreateTopics)
            {
                endpoint.CreateIfMissing();
            }

            endpoint.ConfigureConsumer<TConsumer>(context);

            configure?.Invoke(endpoint);
        });
    }

    public static ClientConfig BuildClientConfig(KafkaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.Validate();

        var clientConfig = new ClientConfig
        {
            BootstrapServers = settings.BootstrapServers,
            SecurityProtocol = settings.ParseSecurityProtocol(),
            AllowAutoCreateTopics = settings.AllowAutoCreateTopics
        };

        if (settings.UsesSasl)
        {
            SaslMechanism? saslMechanism = settings.ParseSaslMechanism();

            if (saslMechanism.HasValue)
            {
                clientConfig.SaslMechanism = saslMechanism.Value;
            }

            if (!string.IsNullOrWhiteSpace(settings.SaslUsername))
            {
                clientConfig.SaslUsername = settings.SaslUsername;
            }

            if (!string.IsNullOrWhiteSpace(settings.SaslPassword))
            {
                clientConfig.SaslPassword = settings.SaslPassword;
            }
        }

        return clientConfig;
    }

    private static void ConfigureHostSecurity(IKafkaHostConfigurator host, KafkaSettings settings)
    {
        if (!settings.UsesSasl)
        {
            return;
        }

        SecurityProtocol securityProtocol = settings.ParseSecurityProtocol();
        SaslMechanism? saslMechanism = settings.ParseSaslMechanism();

        host.UseSasl(sasl =>
        {
            sasl.SecurityProtocol = securityProtocol;

            if (saslMechanism.HasValue)
            {
                sasl.Mechanism = saslMechanism.Value;
            }

            if (!string.IsNullOrWhiteSpace(settings.SaslUsername))
            {
                sasl.Username = settings.SaslUsername;
            }

            if (!string.IsNullOrWhiteSpace(settings.SaslPassword))
            {
                sasl.Password = settings.SaslPassword;
            }
        });
    }
}
