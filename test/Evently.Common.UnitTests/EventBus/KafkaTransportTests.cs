using Confluent.Kafka;
using Evently.Common.Application.EventBus;
using Evently.Common.Infrastructure.EventBus;
using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Evently.Common.UnitTests.EventBus;

public sealed class KafkaTransportTests
{
    public sealed class UserRegisteredSampleEvent(Guid id, DateTime occurredOnUtc)
        : IntegrationEvent(id, occurredOnUtc);

    [Theory]
    [InlineData("Kafka")]
    [InlineData("kafka")]
    [InlineData("KAFKA")]
    public void ResolveTransport_ShouldReturnKafka_WhenConfiguredWithDefaultBootstrapServers(string transport)
    {
        var settings = new MessageBrokerSettings
        {
            Transport = transport
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.Kafka);
    }

    [Fact]
    public void ResolveTransport_ShouldReturnKafka_WhenConfiguredWithCustomBootstrapServers()
    {
        var settings = new MessageBrokerSettings
        {
            Transport = "Kafka",
            Kafka = new KafkaSettings
            {
                BootstrapServers = "evently.kafka:29092"
            }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.Kafka);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveTransport_ShouldFallbackToInMemory_WhenKafkaBootstrapServersMissing(string bootstrapServers)
    {
        var settings = new MessageBrokerSettings
        {
            Transport = "Kafka",
            Kafka = new KafkaSettings
            {
                BootstrapServers = bootstrapServers
            }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.InMemory);
    }

    [Fact]
    public void KafkaSettings_ShouldHaveExpectedDefaults()
    {
        var settings = new KafkaSettings();

        settings.BootstrapServers.Should().Be(KafkaSettings.DefaultBootstrapServers);
        settings.ConsumerGroupId.Should().Be(KafkaSettings.DefaultConsumerGroupId);
        settings.TopicPrefix.Should().Be(KafkaSettings.DefaultTopicPrefix);
        settings.SecurityProtocol.Should().Be(KafkaSettings.DefaultSecurityProtocol);
        settings.SaslMechanism.Should().BeNull();
        settings.SaslUsername.Should().BeNull();
        settings.SaslPassword.Should().BeNull();
        settings.AutoOffsetReset.Should().Be(KafkaSettings.DefaultAutoOffsetReset);
        settings.AllowAutoCreateTopics.Should().BeTrue();
        settings.UsesSasl.Should().BeFalse();
    }

    [Theory]
    [InlineData("Plaintext", SecurityProtocol.Plaintext)]
    [InlineData("plaintext", SecurityProtocol.Plaintext)]
    [InlineData("Ssl", SecurityProtocol.Ssl)]
    [InlineData("SaslPlaintext", SecurityProtocol.SaslPlaintext)]
    [InlineData("SaslSsl", SecurityProtocol.SaslSsl)]
    public void ParseSecurityProtocol_ShouldParseValidValues(string rawValue, SecurityProtocol expected)
    {
        var settings = new KafkaSettings { SecurityProtocol = rawValue };

        settings.ParseSecurityProtocol().Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("InvalidProtocol")]
    [InlineData("999")]
    public void ParseSecurityProtocol_ShouldThrow_WhenValueIsInvalid(string rawValue)
    {
        var settings = new KafkaSettings { SecurityProtocol = rawValue };

        Action act = () => settings.ParseSecurityProtocol();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SecurityProtocol*");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Plain", SaslMechanism.Plain)]
    [InlineData("plain", SaslMechanism.Plain)]
    [InlineData("ScramSha256", SaslMechanism.ScramSha256)]
    [InlineData("ScramSha512", SaslMechanism.ScramSha512)]
    [InlineData("Gssapi", SaslMechanism.Gssapi)]
    [InlineData("OAuthBearer", SaslMechanism.OAuthBearer)]
    public void ParseSaslMechanism_ShouldParseValidValues(string? rawValue, SaslMechanism? expected)
    {
        var settings = new KafkaSettings { SaslMechanism = rawValue };

        settings.ParseSaslMechanism().Should().Be(expected);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("999")]
    public void ParseSaslMechanism_ShouldThrow_WhenValueIsInvalid(string rawValue)
    {
        var settings = new KafkaSettings { SaslMechanism = rawValue };

        Action act = () => settings.ParseSaslMechanism();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SaslMechanism*");
    }

    [Theory]
    [InlineData("Earliest", AutoOffsetReset.Earliest)]
    [InlineData("earliest", AutoOffsetReset.Earliest)]
    [InlineData("Latest", AutoOffsetReset.Latest)]
    [InlineData("Error", AutoOffsetReset.Error)]
    public void ParseAutoOffsetReset_ShouldParseValidValues(string rawValue, AutoOffsetReset expected)
    {
        var settings = new KafkaSettings { AutoOffsetReset = rawValue };

        settings.ParseAutoOffsetReset().Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Beginning")]
    [InlineData("999")]
    public void ParseAutoOffsetReset_ShouldThrow_WhenValueIsInvalid(string rawValue)
    {
        var settings = new KafkaSettings { AutoOffsetReset = rawValue };

        Action act = () => settings.ParseAutoOffsetReset();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*AutoOffsetReset*");
    }

    [Fact]
    public void Validate_ShouldSucceed_ForDefaultPlaintextSettings()
    {
        var settings = new KafkaSettings();

        Action act = settings.Validate;

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidSaslSslSettings()
    {
        string testCredential = Guid.NewGuid().ToString("N");
        var settings = new KafkaSettings
        {
            BootstrapServers = "broker.example.com:9093",
            SecurityProtocol = "SaslSsl",
            SaslMechanism = "ScramSha256",
            SaslUsername = "evently-producer",
            SaslPassword = testCredential
        };

        Action act = settings.Validate;

        act.Should().NotThrow();
        settings.UsesSasl.Should().BeTrue();
    }

    [Fact]
    public void Validate_ShouldThrow_WhenBootstrapServersEmpty()
    {
        var settings = new KafkaSettings { BootstrapServers = " " };

        Action act = settings.Validate;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*BootstrapServers*");
    }

    [Fact]
    public void Validate_ShouldThrow_WhenConsumerGroupIdEmpty()
    {
        var settings = new KafkaSettings { ConsumerGroupId = string.Empty };

        Action act = settings.Validate;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*ConsumerGroupId*");
    }

    [Fact]
    public void Validate_ShouldThrow_WhenSaslProtocolMissingMechanism()
    {
        var settings = new KafkaSettings
        {
            SecurityProtocol = "SaslSsl"
        };

        Action act = settings.Validate;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SaslMechanism*");
    }

    [Fact]
    public void Validate_ShouldThrow_WhenSaslPlainMissingUsername()
    {
        string testCredential = Guid.NewGuid().ToString("N");
        var settings = new KafkaSettings
        {
            SecurityProtocol = "SaslPlaintext",
            SaslMechanism = "Plain",
            SaslPassword = testCredential
        };

        Action act = settings.Validate;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SaslUsername*");
    }

    [Fact]
    public void Validate_ShouldThrow_WhenSaslScramMissingPassword()
    {
        var settings = new KafkaSettings
        {
            SecurityProtocol = "SaslSsl",
            SaslMechanism = "ScramSha512",
            SaslUsername = "evently"
        };

        Action act = settings.Validate;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SaslPassword*");
    }

    [Fact]
    public void GetTopicName_ShouldReturnPrefixedKebabCaseTopicName()
    {
        var settings = new KafkaSettings();

        Type eventType = typeof(UserRegisteredSampleEvent);
        string genericName = settings.GetTopicName<UserRegisteredSampleEvent>();
        string typeName = settings.GetTopicName(eventType);

        genericName.Should().Be("evently-user-registered-sample-event");
        typeName.Should().Be(genericName);
    }

    [Theory]
    [InlineData("orders", "orders-user-registered-sample-event")]
    [InlineData(" Evently- ", "evently-user-registered-sample-event")]
    [InlineData("", "user-registered-sample-event")]
    [InlineData("   ", "user-registered-sample-event")]
    public void GetTopicName_ShouldRespectTopicPrefix(string prefix, string expected)
    {
        var settings = new KafkaSettings { TopicPrefix = prefix };

        settings.GetTopicName<UserRegisteredSampleEvent>().Should().Be(expected);
    }

    [Theory]
    [InlineData("UserRegisteredIntegrationEvent", "user-registered-integration-event")]
    [InlineData("HTTPRequestEvent", "http-request-event")]
    [InlineData("Order2Created", "order2-created")]
    [InlineData("already-kebab", "already-kebab")]
    [InlineData("under_score_name", "under-score-name")]
    [InlineData("GenericEvent`1", "generic-event")]
    public void ToKebabCase_ShouldFormatIdentifiersDeterministically(string input, string expected)
    {
        KafkaTopicNaming.ToKebabCase(input).Should().Be(expected);
    }

    [Fact]
    public void GetTopicUri_ShouldReturnMassTransitTopicSchemeUri()
    {
        Uri topicUri = KafkaTopicNaming.GetTopicUri("evently-order-created");

        topicUri.Should().Be(new Uri("topic:evently-order-created"));
    }

    [Fact]
    public void BuildClientConfig_ShouldMapSecurityAndAutoCreateSettings()
    {
        string testCredential = Guid.NewGuid().ToString("N");
        var settings = new KafkaSettings
        {
            BootstrapServers = "kafka-1:9093,kafka-2:9093",
            SecurityProtocol = "SaslSsl",
            SaslMechanism = "ScramSha256",
            SaslUsername = "svc-evently",
            SaslPassword = testCredential,
            AllowAutoCreateTopics = false
        };

        ClientConfig clientConfig = KafkaRiderExtensions.BuildClientConfig(settings);

        clientConfig.BootstrapServers.Should().Be("kafka-1:9093,kafka-2:9093");
        clientConfig.SecurityProtocol.Should().Be(SecurityProtocol.SaslSsl);
        clientConfig.SaslMechanism.Should().Be(SaslMechanism.ScramSha256);
        clientConfig.SaslUsername.Should().Be("svc-evently");
        clientConfig.SaslPassword.Should().Be(testCredential);
        clientConfig.AllowAutoCreateTopics.Should().BeFalse();
    }

    [Fact]
    public async Task ConfigureKafkaRider_ShouldRegisterBusRiderAndProducersInDi()
    {
        var settings = new KafkaSettings
        {
            BootstrapServers = "localhost:9092",
            ConsumerGroupId = "evently-tests",
            TopicPrefix = "evently"
        };

        bool riderCallbackInvoked = false;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMassTransit(configure =>
        {
            configure.ConfigureKafkaRider(
                settings,
                [
                    rider =>
                    {
                        rider.AddKafkaProducer<UserRegisteredSampleEvent>(settings);
                        riderCallbackInvoked = true;
                    }
                ]);
        });
        services.AddKafkaIntegrationEventProducer(settings);

        var options = new ServiceProviderOptions { ValidateScopes = true };
        await using ServiceProvider serviceProvider = services.BuildServiceProvider(options);

        riderCallbackInvoked.Should().BeTrue();
        serviceProvider.GetService<IBus>().Should().NotBeNull();
        serviceProvider.GetService<IBusControl>().Should().NotBeNull();
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IKafkaRider));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(ITopicProducerProvider));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(ITopicProducer<UserRegisteredSampleEvent>));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IKafkaIntegrationEventProducer));
    }

    [Fact]
    public async Task ConfigureKafkaRider_ShouldConfigureSaslHostInDi_WhenSaslEnabled()
    {
        string testCredential = Guid.NewGuid().ToString("N");
        var settings = new KafkaSettings
        {
            BootstrapServers = "broker.example.com:9093",
            SecurityProtocol = "SaslSsl",
            SaslMechanism = "Plain",
            SaslUsername = "api-key",
            SaslPassword = testCredential
        };

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMassTransit(configure => configure.ConfigureKafkaRider(settings));

        var options = new ServiceProviderOptions { ValidateScopes = true };
        await using ServiceProvider serviceProvider = services.BuildServiceProvider(options);

        serviceProvider.GetService<IBus>().Should().NotBeNull();
        serviceProvider.GetService<IBusControl>().Should().NotBeNull();
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IKafkaRider));
    }

    [Fact]
    public void ConfigureKafkaRider_ShouldThrow_WhenSettingsInvalid()
    {
        var invalidSettings = new KafkaSettings
        {
            BootstrapServers = string.Empty
        };

        var services = new ServiceCollection();

        Action act = () => services.AddMassTransit(configure => configure.ConfigureKafkaRider(invalidSettings));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*BootstrapServers*");
    }

    [Fact]
    public async Task KafkaIntegrationEventProducer_ShouldProduceToPrefixedTopicUri()
    {
        var settings = new KafkaSettings { TopicPrefix = "evently" };
        var expectedUri = new Uri("topic:evently-user-registered-sample-event");
        var sampleEvent = new UserRegisteredSampleEvent(Guid.NewGuid(), DateTime.UtcNow);

        ITopicProducer<Null, UserRegisteredSampleEvent> topicProducer =
            Substitute.For<ITopicProducer<Null, UserRegisteredSampleEvent>>();
        ITopicProducerProvider topicProducerProvider = Substitute.For<ITopicProducerProvider>();
        topicProducerProvider.GetProducer<Null, UserRegisteredSampleEvent>(expectedUri).Returns(topicProducer);

        var producer = new KafkaIntegrationEventProducer(topicProducerProvider, settings);
        using var cts = new CancellationTokenSource();

        await producer.ProduceAsync(sampleEvent, cts.Token);

        topicProducerProvider.Received(1).GetProducer<Null, UserRegisteredSampleEvent>(expectedUri);
        await topicProducer.Received(1).Produce(
            null!,
            sampleEvent,
            Arg.Any<IPipe<KafkaSendContext<Null, UserRegisteredSampleEvent>>>(),
            cts.Token);
    }
}
