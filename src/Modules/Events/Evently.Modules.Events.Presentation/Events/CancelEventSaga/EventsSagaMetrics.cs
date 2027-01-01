using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Evently.Modules.Events.Presentation.Events.CancelEventSaga;

internal static class EventsSagaMetrics
{
    public const string MeterName = "Evently.Events";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly Histogram<double> SagaDurationSeconds = Meter.CreateHistogram<double>(
        "evently.saga.duration",
        unit: "s",
        description: "End-to-end duration of distributed sagas in seconds.");

    private static readonly Counter<long> SagaOutcomes = Meter.CreateCounter<long>(
        "evently.saga.outcomes",
        unit: "{saga}",
        description: "Total distributed saga terminal or timeout outcomes.");

    public static void RecordCancelEventCompleted(DateTime? startedAtUtc, DateTime completedAtUtc)
    {
        Record("cancel_event", "completed", startedAtUtc, completedAtUtc);
    }

    public static void RecordCancelEventTimedOut(DateTime? startedAtUtc, DateTime timedOutAtUtc)
    {
        Record("cancel_event", "timed_out", startedAtUtc, timedOutAtUtc);
    }

    private static void Record(string sagaName, string outcome, DateTime? startedAtUtc, DateTime endedAtUtc)
    {
        var tags = new TagList
        {
            { "saga", sagaName },
            { "outcome", outcome }
        };

        SagaOutcomes.Add(1, tags);

        if (startedAtUtc.HasValue)
        {
            double elapsedSeconds = Math.Max(0.0, (endedAtUtc - startedAtUtc.Value).TotalSeconds);
            SagaDurationSeconds.Record(elapsedSeconds, tags);
        }
    }
}
