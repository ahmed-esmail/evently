using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quartz;

namespace Evently.Modules.Attendance.Infrastructure.Inbox;

internal static class ConfigureProcessInboxJob
{
    public static void Configure(IQuartzBuilder builder)
    {
        string jobName = typeof(ProcessInboxJob).FullName!;

        builder
            .AddJob<ProcessInboxJob>(configure => configure.WithIdentity(jobName))
            .AddTrigger((serviceProvider, configure) =>
            {
                InboxOptions inboxOptions = serviceProvider.GetRequiredService<IOptions<InboxOptions>>().Value;

                configure
                    .ForJob(jobName)
                    .WithSimpleSchedule(schedule =>
                        schedule
                            .WithInterval(TimeSpan.FromSeconds(inboxOptions.IntervalInSeconds))
                            .RepeatForever());
            });
    }
}
