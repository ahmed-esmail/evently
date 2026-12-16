using Evently.Common.Infrastructure.EventBus;
using FluentAssertions;

namespace Evently.Common.UnitTests.Infrastructure;

public sealed class MessageBrokerSettingsTests
{
    [Fact]
    public void ResolveTransport_ShouldDefaultToInMemory()
    {
        var settings = new MessageBrokerSettings();

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.InMemory);
    }

    [Theory]
    [InlineData("RabbitMQ")]
    [InlineData("rabbitmq")]
    public void ResolveTransport_ShouldReturnRabbitMq_WhenConfiguredWithHost(string transport)
    {
        var settings = new MessageBrokerSettings
        {
            Transport = transport,
            RabbitMq = new RabbitMqSettings
            {
                Host = "amqp://localhost:5672"
            }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.RabbitMq);
    }

    [Fact]
    public void ResolveTransport_ShouldFallbackToInMemory_WhenRabbitMqHostMissing()
    {
        var settings = new MessageBrokerSettings
        {
            Transport = "RabbitMQ",
            RabbitMq = new RabbitMqSettings { Host = string.Empty }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.InMemory);
    }

    [Theory]
    [InlineData("AzureServiceBus")]
    [InlineData("azureservicebus")]
    public void ResolveTransport_ShouldReturnAzureServiceBus_WhenConfiguredWithConnectionString(string transport)
    {
        var settings = new MessageBrokerSettings
        {
            Transport = transport,
            AzureServiceBus = new AzureServiceBusSettings
            {
                ConnectionString = "Endpoint=sb://example.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=test"
            }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.AzureServiceBus);
    }

    [Fact]
    public void ResolveTransport_ShouldFallbackToInMemory_WhenAzureServiceBusConnectionStringMissing()
    {
        var settings = new MessageBrokerSettings
        {
            Transport = "AzureServiceBus",
            AzureServiceBus = new AzureServiceBusSettings { ConnectionString = "   " }
        };

        settings.ResolveTransport().Should().Be(MessageBrokerTransport.InMemory);
    }
}
