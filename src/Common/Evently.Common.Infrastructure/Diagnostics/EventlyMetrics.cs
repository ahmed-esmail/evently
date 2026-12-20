using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Evently.Common.Infrastructure.Diagnostics;

public static class EventlyMetrics
{
    public const string MeterName = "Evently";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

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

    private static readonly Counter<long> CacheLookups = Meter.CreateCounter<long>(
        "evently.cache.lookups",
        unit: "{lookup}",
        description: "Total distributed cache lookups partitioned by hit/miss/error outcome.");

    private static readonly Counter<long> IntegrationEventsPublished = Meter.CreateCounter<long>(
        "evently.eventbus.messages.published",
        unit: "{message}",
        description: "Total integration events published to the configured event bus transport.");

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

    public static void RecordCacheLookup(string outcome)
    {
        CacheLookups.Add(1, new TagList { { "outcome", outcome } });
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
}
