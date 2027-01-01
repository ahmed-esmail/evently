using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Evently.Common.Infrastructure.Diagnostics;

public static class EventlyMetrics
{
    public const string MeterName = "Evently";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly ConcurrentDictionary<string, BacklogState> BacklogByQueue = new(StringComparer.Ordinal);

    private static readonly Counter<long> OutboxMessagesProcessed = Meter.CreateCounter<long>(
        "evently.outbox.messages.processed",
        unit: "{message}",
        description: "Total outbox messages processed across modules.");

    private static readonly Counter<long> OutboxMessagesRetried = Meter.CreateCounter<long>(
        "evently.outbox.messages.retried",
        unit: "{message}",
        description: "Total outbox message retry attempts scheduled after transient failures.");

    private static readonly Counter<long> OutboxMessagesDeadLettered = Meter.CreateCounter<long>(
        "evently.outbox.messages.dead_lettered",
        unit: "{message}",
        description: "Total outbox messages dead-lettered after exhausting retries.");

    private static readonly Counter<long> InboxMessagesProcessed = Meter.CreateCounter<long>(
        "evently.inbox.messages.processed",
        unit: "{message}",
        description: "Total inbox messages processed across modules.");

    private static readonly Counter<long> InboxMessagesRetried = Meter.CreateCounter<long>(
        "evently.inbox.messages.retried",
        unit: "{message}",
        description: "Total inbox message retry attempts scheduled after transient failures.");

    private static readonly Counter<long> InboxMessagesDeadLettered = Meter.CreateCounter<long>(
        "evently.inbox.messages.dead_lettered",
        unit: "{message}",
        description: "Total inbox messages dead-lettered after exhausting retries.");

    private static readonly Counter<long> DeadLetterReplayed = Meter.CreateCounter<long>(
        "evently.messaging.dlq.replayed",
        unit: "{message}",
        description: "Total dead-lettered messages manually replayed by operators.");

    private static readonly Counter<long> DeadLetterResolved = Meter.CreateCounter<long>(
        "evently.messaging.dlq.resolved",
        unit: "{message}",
        description: "Total dead-lettered messages manually marked as resolved by operators.");

    private static readonly Counter<long> CacheLookups = Meter.CreateCounter<long>(
        "evently.cache.lookups",
        unit: "{lookup}",
        description: "Total distributed cache lookups partitioned by hit/miss/error outcome.");

    private static readonly Counter<long> CacheStampedeWaits = Meter.CreateCounter<long>(
        "evently.cache.stampede_waits",
        unit: "{request}",
        description: "Total concurrent cache misses coalesced by single-flight stampede protection.");

    private static readonly Counter<long> IntegrationEventsPublished = Meter.CreateCounter<long>(
        "evently.eventbus.messages.published",
        unit: "{message}",
        description: "Total integration events published to the configured event bus transport.");

    static EventlyMetrics()
    {
        _ = Meter.CreateObservableGauge(
            "evently.outbox.oldest_unprocessed_age",
            ObserveOutboxOldestAge,
            unit: "s",
            description: "Age in seconds of the oldest unprocessed outbox message per module.");

        _ = Meter.CreateObservableGauge(
            "evently.inbox.oldest_unprocessed_age",
            ObserveInboxOldestAge,
            unit: "s",
            description: "Age in seconds of the oldest unprocessed inbox message per module.");

        _ = Meter.CreateObservableGauge(
            "evently.outbox.backlog_count",
            ObserveOutboxBacklogCount,
            unit: "{message}",
            description: "Number of unprocessed outbox messages per module.");

        _ = Meter.CreateObservableGauge(
            "evently.inbox.backlog_count",
            ObserveInboxBacklogCount,
            unit: "{message}",
            description: "Number of unprocessed inbox messages per module.");
    }

    public static void RecordOutboxOutcome(string module, bool succeeded, bool deadLettered)
    {
        var tags = new TagList { { "module", module } };

        if (succeeded)
        {
            OutboxMessagesProcessed.Add(1, tags);
        }
        else if (deadLettered)
        {
            OutboxMessagesDeadLettered.Add(1, tags);
        }
        else
        {
            OutboxMessagesRetried.Add(1, tags);
        }
    }

    public static void RecordInboxOutcome(string module, bool succeeded, bool deadLettered)
    {
        var tags = new TagList { { "module", module } };

        if (succeeded)
        {
            InboxMessagesProcessed.Add(1, tags);
        }
        else if (deadLettered)
        {
            InboxMessagesDeadLettered.Add(1, tags);
        }
        else
        {
            InboxMessagesRetried.Add(1, tags);
        }
    }

    public static void UpdateMessagingBacklog(
        string module,
        string direction,
        long pendingCount,
        double oldestUnprocessedAgeSeconds)
    {
        string key = $"{direction}:{module}";
        BacklogByQueue[key] = new BacklogState(module, direction, pendingCount, oldestUnprocessedAgeSeconds);
    }

    public static void RecordDeadLetterReplayed(string module, string direction)
    {
        DeadLetterReplayed.Add(
            1,
            new TagList
            {
                { "module", module },
                { "direction", direction }
            });
    }

    public static void RecordDeadLetterResolved(string module, string direction)
    {
        DeadLetterResolved.Add(
            1,
            new TagList
            {
                { "module", module },
                { "direction", direction }
            });
    }

    public static void RecordCacheLookup(string outcome)
    {
        CacheLookups.Add(1, new TagList { { "outcome", outcome } });
    }

    public static void RecordCacheStampedeWait()
    {
        CacheStampedeWaits.Add(1);
    }

    public static void RecordIntegrationEventPublished(string eventType, string transport)
    {
        IntegrationEventsPublished.Add(
            1,
            new TagList
            {
                { "event.type", eventType },
                { "transport", transport }
            });
    }

    private static IEnumerable<Measurement<double>> ObserveOutboxOldestAge() =>
        BacklogByQueue.Values
            .Where(s => string.Equals(s.Direction, "outbox", StringComparison.Ordinal))
            .Select(s => new Measurement<double>(s.OldestAgeSeconds, new KeyValuePair<string, object?>("module", s.Module)));

    private static IEnumerable<Measurement<double>> ObserveInboxOldestAge() =>
        BacklogByQueue.Values
            .Where(s => string.Equals(s.Direction, "inbox", StringComparison.Ordinal))
            .Select(s => new Measurement<double>(s.OldestAgeSeconds, new KeyValuePair<string, object?>("module", s.Module)));

    private static IEnumerable<Measurement<long>> ObserveOutboxBacklogCount() =>
        BacklogByQueue.Values
            .Where(s => string.Equals(s.Direction, "outbox", StringComparison.Ordinal))
            .Select(s => new Measurement<long>(s.PendingCount, new KeyValuePair<string, object?>("module", s.Module)));

    private static IEnumerable<Measurement<long>> ObserveInboxBacklogCount() =>
        BacklogByQueue.Values
            .Where(s => string.Equals(s.Direction, "inbox", StringComparison.Ordinal))
            .Select(s => new Measurement<long>(s.PendingCount, new KeyValuePair<string, object?>("module", s.Module)));

    private sealed record BacklogState(
        string Module,
        string Direction,
        long PendingCount,
        double OldestAgeSeconds);
}
