using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

[DisallowConcurrentExecution]
internal sealed class ReconcilePaymentsJob(
    IServiceScopeFactory scopeFactory,
    ILogger<ReconcilePaymentsJob> logger) : IJob
{
    internal const string JobName = "Evently.Modules.Ticketing.Infrastructure.Payments.ReconcilePaymentsJob";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            ISender sender = scope.ServiceProvider.GetRequiredService<ISender>();
            Result<int> result = await sender.Send(new ReconcilePaymentsCommand(), cancellationToken);

            if (result.IsSuccess && result.Value > 0)
            {
                logger.LogInformation("Reconciled {Count} pending payment refunds.", result.Value);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Failed to run payment reconciliation job.");
        }
    }
}
