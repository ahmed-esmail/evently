using System.Reflection;
using Evently.Common.Infrastructure.Messaging;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Evently.Common.UnitTests.Infrastructure;

public sealed class ModuleMessagingTests
{
    [Fact]
    public void AddModuleMessaging_ShouldKeepJobKeysAndSettingsSeparate()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["First:Inbox:BatchSize"] = "11",
                ["First:Outbox:BatchSize"] = "12",
                ["Second:Inbox:BatchSize"] = "21",
                ["Second:Outbox:BatchSize"] = "22",
                ["First:Inbox:IntervalInSeconds"] = "3",
                ["Second:Inbox:IntervalInSeconds"] = "7"
            })
            .Build();

        var services = new ServiceCollection();
        Assembly application = typeof(ModuleMessagingTests).Assembly;
        Assembly presentation = typeof(ModuleMessagingExtensions).Assembly;
        services.AddModuleMessaging(configuration.GetSection("First"), "first", application, presentation);
        services.AddModuleMessaging(configuration.GetSection("Second"), "second", application, presentation);

        using ServiceProvider provider = services.BuildServiceProvider();
        IOptionsMonitor<MessageOptions> options = provider.GetRequiredService<IOptionsMonitor<MessageOptions>>();
        var queues = provider.GetServices<MessageQueue>().ToDictionary(q => q.JobName);

        queues.Should().HaveCount(4);
        const string firstInbox = "Evently.Modules.First.Infrastructure.Inbox.ProcessInboxJob";
        const string firstOutbox = "Evently.Modules.First.Infrastructure.Outbox.ProcessOutboxJob";
        const string secondInbox = "Evently.Modules.Second.Infrastructure.Inbox.ProcessInboxJob";
        const string secondOutbox = "Evently.Modules.Second.Infrastructure.Outbox.ProcessOutboxJob";
        queues[firstInbox].HandlerAssembly.Should().BeSameAs(presentation);
        queues[firstOutbox].HandlerAssembly.Should().BeSameAs(application);
        options.Get(firstInbox).BatchSize.Should().Be(11);
        options.Get(firstOutbox).BatchSize.Should().Be(12);
        options.Get(secondInbox).BatchSize.Should().Be(21);
        options.Get(secondOutbox).BatchSize.Should().Be(22);
        options.Get(firstInbox).IntervalInSeconds.Should().Be(3);
        options.Get(secondInbox).IntervalInSeconds.Should().Be(7);
    }

    [Theory]
    [InlineData("first.second")]
    [InlineData("first\"")]
    [InlineData("first\n")]
    [InlineData("")]
    public void AddModuleMessaging_ShouldRejectInvalidSchemaNames(string schema)
    {
        var services = new ServiceCollection();
        IConfigurationSection section = new ConfigurationBuilder().Build().GetSection("First");
        Assembly assembly = typeof(ModuleMessagingTests).Assembly;

        Action register = () => services.AddModuleMessaging(section, schema, assembly, assembly);

        register.Should().Throw<ArgumentException>().WithParameterName(nameof(schema));
    }
}
