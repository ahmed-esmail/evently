using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Evently.Modules.Attendance.Application.Diagnostics;

internal static class AttendanceMetrics
{
    public const string MeterName = "Evently.Attendance";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly Counter<long> CheckInAttempts = Meter.CreateCounter<long>(
        "evently.checkins.attempts",
        unit: "{attempt}",
        description: "Total attendee check-in attempts partitioned by outcome.");

    public static void RecordCheckInOutcome(string outcome)
    {
        CheckInAttempts.Add(1, new TagList { { "outcome", outcome } });
    }
}
