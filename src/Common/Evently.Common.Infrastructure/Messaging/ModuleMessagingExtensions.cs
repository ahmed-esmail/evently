using System.Reflection;
using Evently.Common.Application.EventBus;
using Evently.Common.Application.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Quartz;

namespace Evently.Common.Infrastructure.Messaging;

public static class ModuleMessagingExtensions
{
    public static IServiceCollection AddModuleMessaging(
        this IServiceCollection services,
        IConfigurationSection module,
        string schema,
        Assembly applicationAssembly,
        Assembly presentationAssembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(applicationAssembly);
        ArgumentNullException.ThrowIfNull(presentationAssembly);

        RegisterHandlers<IDomainEventHandler>(services, applicationAssembly);
        RegisterHandlers<IIntegrationEventHandler>(services, presentationAssembly);

        AddQueue(services, module, schema, MessageDirection.Outbox, applicationAssembly);
        AddQueue(services, module, schema, MessageDirection.Inbox, presentationAssembly);

        services.TryAddScoped<IMessagingOperationsService, MessagingOperationsService>();

        return services;
    }

    private static void RegisterHandlers<THandler>(IServiceCollection services, Assembly assembly)
    {
        foreach (Type type in assembly.GetTypes().Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(THandler))))
        {
            services.TryAddScoped(type);
        }
    }

    private static void AddQueue(
        IServiceCollection services,
        IConfigurationSection module,
        string schema,
        MessageDirection direction,
        Assembly handlerAssembly)
    {
        var queue = new MessageQueue(module.Key, direction, handlerAssembly, new MessageStore(schema, direction));
        services.AddSingleton(queue);
        services.Configure<MessageOptions>(queue.JobName, module.GetSection(direction.ToString()));

        services.ConfigureAllQuartzSchedulers(builder => builder
            .AddJob<ProcessMessagesJob>(job => job.WithIdentity(queue.JobName))
            .AddTrigger((provider, trigger) =>
            {
                MessageOptions options = provider.GetRequiredService<IOptionsMonitor<MessageOptions>>().Get(queue.JobName);
                trigger.ForJob(queue.JobName)
                    .WithSimpleSchedule(schedule => schedule
                        .WithInterval(TimeSpan.FromSeconds(options.IntervalInSeconds))
                        .RepeatForever());
            }));
    }
}
