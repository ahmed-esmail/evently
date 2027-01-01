using System.Data.Common;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Diagnostics;

namespace Evently.Common.Infrastructure.Messaging;

internal sealed class MessagingOperationsService(
    IEnumerable<MessageQueue> queues,
    IDbConnectionFactory dbConnectionFactory,
    IDateTimeProvider clock) : IMessagingOperationsService
{
    public async Task<IReadOnlyCollection<QueueBacklogSnapshot>> GetBacklogAsync(
        CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        DateTime utcNow = clock.UtcNow;
        List<QueueBacklogSnapshot> snapshots = [];

        foreach (MessageQueue queue in queues
            .OrderBy(q => q.Module, StringComparer.OrdinalIgnoreCase)
            .ThenBy(q => q.Direction))
        {
            string direction = FormatDirection(queue.Direction);
            MessageStore.BacklogSummary summary = await queue.Store.GetBacklogSummaryAsync(
                connection,
                utcNow,
                cancellationToken);

            EventlyMetrics.UpdateMessagingBacklog(
                queue.Module,
                direction,
                summary.PendingCount,
                summary.OldestUnprocessedAgeSeconds);

            snapshots.Add(new QueueBacklogSnapshot(
                queue.Module,
                direction,
                summary.PendingCount,
                summary.DeadLetterCount,
                summary.OldestUnprocessedAgeSeconds));
        }

        return snapshots;
    }

    public async Task<IReadOnlyCollection<DeadLetterMessage>> GetDeadLettersAsync(
        string? module = null,
        string? direction = null,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<MessageQueue> matchingQueues = queues;

        if (!string.IsNullOrWhiteSpace(module))
        {
            matchingQueues = matchingQueues.Where(q =>
                string.Equals(q.Module, module, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(direction))
        {
            matchingQueues = matchingQueues.Where(q =>
                string.Equals(FormatDirection(q.Direction), direction, StringComparison.OrdinalIgnoreCase));
        }

        int clampedLimit = Math.Clamp(limit, 1, 200);
        int clampedOffset = Math.Max(0, offset);

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        List<DeadLetterMessage> messages = [];

        foreach (MessageQueue queue in matchingQueues
            .OrderBy(q => q.Module, StringComparer.OrdinalIgnoreCase)
            .ThenBy(q => q.Direction))
        {
            string dir = FormatDirection(queue.Direction);
            IReadOnlyCollection<MessageStore.DeadLetterRow> rows = await queue.Store.GetDeadLettersAsync(
                connection,
                clampedLimit,
                clampedOffset,
                cancellationToken);

            foreach (MessageStore.DeadLetterRow row in rows)
            {
                messages.Add(new DeadLetterMessage(
                    queue.Module,
                    dir,
                    row.Id,
                    row.Type,
                    row.Content,
                    row.OccurredOnUtc,
                    row.ProcessedOnUtc,
                    row.Error));
            }
        }

        return messages
            .OrderByDescending(m => m.ProcessedOnUtc)
            .ThenByDescending(m => m.Id)
            .Take(clampedLimit)
            .ToList();
    }

    public async Task<Result> ReplayDeadLetterAsync(
        string module,
        string direction,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        MessageQueue? queue = FindQueue(module, direction);
        if (queue is null)
        {
            return Result.Failure(Error.NotFound(
                "Messaging.QueueNotFound",
                $"No messaging queue found for module '{module}' and direction '{direction}'."));
        }

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        bool replayed = await queue.Store.ReplayDeadLetterAsync(connection, messageId, cancellationToken);

        if (!replayed)
        {
            return Result.Failure(Error.NotFound(
                "Messaging.DeadLetterNotFound",
                $"Dead-letter message '{messageId}' was not found in {queue.Module} {FormatDirection(queue.Direction)}."));
        }

        EventlyMetrics.RecordDeadLetterReplayed(queue.Module, FormatDirection(queue.Direction));
        return Result.Success();
    }

    public async Task<Result> ResolveDeadLetterAsync(
        string module,
        string direction,
        Guid messageId,
        string? resolutionNote = null,
        CancellationToken cancellationToken = default)
    {
        MessageQueue? queue = FindQueue(module, direction);
        if (queue is null)
        {
            return Result.Failure(Error.NotFound(
                "Messaging.QueueNotFound",
                $"No messaging queue found for module '{module}' and direction '{direction}'."));
        }

        await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();
        bool resolved = await queue.Store.ResolveDeadLetterAsync(
            connection,
            messageId,
            resolutionNote ?? string.Empty,
            clock.UtcNow,
            cancellationToken);

        if (!resolved)
        {
            return Result.Failure(Error.NotFound(
                "Messaging.DeadLetterNotFound",
                $"Dead-letter message '{messageId}' was not found in {queue.Module} {FormatDirection(queue.Direction)}."));
        }

        EventlyMetrics.RecordDeadLetterResolved(queue.Module, FormatDirection(queue.Direction));
        return Result.Success();
    }

    private MessageQueue? FindQueue(string module, string direction) =>
        queues.FirstOrDefault(q =>
            string.Equals(q.Module, module, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(FormatDirection(q.Direction), direction, StringComparison.OrdinalIgnoreCase));

    private static string FormatDirection(MessageDirection direction) =>
        direction == MessageDirection.Inbox ? "inbox" : "outbox";
}
