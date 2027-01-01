using Microsoft.Extensions.Logging;
using Quartz;

namespace Evently.Common.Infrastructure.Idempotency;

[DisallowConcurrentExecution]
internal sealed class CleanupExpiredIdempotencyRecordsJob(
    PostgresIdempotencyStore idempotencyStore,
    ILogger<CleanupExpiredIdempotencyRecordsJob> logger) : IJob
{
    internal const string JobName = "Evently.Common.Infrastructure.Idempotency.CleanupExpiredIdempotencyRecordsJob";
    private const int DefaultBatchSize = 500;

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            int deleted = await idempotencyStore.CleanupExpiredAsync(DefaultBatchSize, cancellationToken);
            if (deleted > 0)
            {
                logger.LogInformation("Removed {Count} expired idempotency records.", deleted);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Failed to clean up expired idempotency records.");
        }
    }
}
