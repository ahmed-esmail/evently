using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Application.Reservations.ReleaseExpiredReservations;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace Evently.Modules.Ticketing.Infrastructure.Reservations;

[DisallowConcurrentExecution]
internal sealed class ReleaseExpiredReservationsJob(
    IServiceScopeFactory scopeFactory,
    IOptions<ReservationOptions> options,
    ILogger<ReleaseExpiredReservationsJob> logger) : IJob
{
    internal const string JobName = "Evently.Modules.Ticketing.Infrastructure.Reservations.ReleaseExpiredReservationsJob";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            ISender sender = scope.ServiceProvider.GetRequiredService<ISender>();
            Result<int> result = await sender.Send(
                new ReleaseExpiredReservationsCommand(options.Value.CleanupBatchSize),
                cancellationToken);

            if (result.IsSuccess && result.Value > 0)
            {
                logger.LogInformation("Expired and released {Count} ticket reservations.", result.Value);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Failed to release expired ticket reservations.");
        }
    }
}
