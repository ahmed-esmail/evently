using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quartz;

namespace Evently.Modules.Attendance.Infrastructure.Outbox;

internal static class ConfigureProcessOutboxJob
{
    public static void Configure(IQuartzBuilder builder)
    {
        string jobName = typeof(ProcessOutboxJob).FullName!;

        builder
            .AddJob<ProcessOutboxJob>(configure => configure.WithIdentity(jobName))
            .AddTrigger((serviceProvider, configure) =>
            {
                OutboxOptions outboxOptions = serviceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;

                configure
                    .ForJob(jobName)
                    .WithSimpleSchedule(schedule =>
                        schedule
                            .WithInterval(TimeSpan.FromSeconds(outboxOptions.IntervalInSeconds))
                            .RepeatForever());
            });
    }
}
