using System.Data.Common;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Infrastructure.Diagnostics;
using Evently.Common.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace Evently.Common.Infrastructure.Messaging;

[DisallowConcurrentExecution]
internal sealed class ProcessMessagesJob(
    IEnumerable<MessageQueue> queues,
    IOptionsSnapshot<MessageOptions> options,
    IDbConnectionFactory connectionFactory,
    IServiceScopeFactory scopeFactory,
    IDateTimeProvider clock,
    ILogger<ProcessMessagesJob> logger) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        MessageQueue queue = queues.Single(q => q.JobName == context.JobDetail.Key.Name);
        int batchSize = options.Get(queue.JobName).BatchSize;

        logger.LogInformation("{Module} - Beginning to process {Direction} messages", queue.Module, queue.Direction);

        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        IEnumerable<MessageStore.PendingMessage> messages = await queue.Store.GetBatchAsync(
            connection, transaction, batchSize, cancellationToken);

        foreach (MessageStore.PendingMessage message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MessageRetryPolicy.RetryOutcome outcome = await ProcessAsync(queue, message, cancellationToken);
            await queue.Store.UpdateAsync(connection, transaction, message.Id, outcome, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("{Module} - Completed processing {Direction} messages", queue.Module, queue.Direction);
    }

    private async Task<MessageRetryPolicy.RetryOutcome> ProcessAsync(
        MessageQueue queue,
        MessageStore.PendingMessage message,
        CancellationToken cancellationToken)
    {
        Exception? error = null;
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            await MessageDispatcher.DispatchAsync(queue, message.Content, scope.ServiceProvider, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "{Module} - Exception while processing {Direction} message {MessageId}",
                queue.Module, queue.Direction, message.Id);
            error = exception;
        }

        MessageRetryPolicy.RetryOutcome outcome = MessageRetryPolicy.Evaluate(message.Error, error, clock.UtcNow);
        if (queue.Direction == MessageDirection.Inbox)
        {
            EventlyMetrics.RecordInboxOutcome(queue.Module, error is null, outcome.IsDeadLettered);
        }
        else
        {
            EventlyMetrics.RecordOutboxOutcome(queue.Module, error is null, outcome.IsDeadLettered);
        }

        if (outcome.IsDeadLettered)
        {
            logger.LogCritical(error, "{Module} - {Direction} message {MessageId} dead-lettered after {Attempts} attempts",
                queue.Module, queue.Direction, message.Id, outcome.AttemptCount);
        }

        return outcome;
    }
}
