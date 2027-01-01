using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Evently.Modules.Ticketing.Application.Diagnostics;

public static class TicketingMetrics
{
    public const string MeterName = "Evently.Ticketing";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly Counter<long> CheckoutAttempts = Meter.CreateCounter<long>(
        "evently.checkout.attempts",
        unit: "{checkout}",
        description: "Total checkout attempts partitioned by outcome.");

    private static readonly Histogram<double> CheckoutDurationSeconds = Meter.CreateHistogram<double>(
        "evently.checkout.duration",
        unit: "s",
        description: "Checkout end-to-end processing duration in seconds.");

    private static readonly Counter<long> InventoryContention = Meter.CreateCounter<long>(
        "evently.inventory.contention",
        unit: "{event}",
        description: "Total inventory contention events (lock contention or insufficient stock).");

    private static readonly Counter<long> ReservationsCreated = Meter.CreateCounter<long>(
        "evently.reservations.created",
        unit: "{reservation}",
        description: "Total ticket reservations created.");

    private static readonly Counter<long> ReservationsConfirmed = Meter.CreateCounter<long>(
        "evently.reservations.confirmed",
        unit: "{reservation}",
        description: "Total ticket reservations confirmed into paid orders.");

    private static readonly Counter<long> ReservationsExpired = Meter.CreateCounter<long>(
        "evently.reservations.expired",
        unit: "{reservation}",
        description: "Total ticket reservations automatically expired and released.");

    private static readonly Counter<long> ReservationsReleased = Meter.CreateCounter<long>(
        "evently.reservations.released",
        unit: "{reservation}",
        description: "Total ticket reservations explicitly released or compensated.");

    private static readonly Counter<long> PaymentAttempts = Meter.CreateCounter<long>(
        "evently.payments.attempts",
        unit: "{payment}",
        description: "Total external payment attempts partitioned by outcome.");

    private static readonly Histogram<double> RefundDurationSeconds = Meter.CreateHistogram<double>(
        "evently.refunds.duration",
        unit: "s",
        description: "Refund processing duration in seconds.");

    public static void RecordCheckoutAttempt(string outcome, double durationSeconds)
    {
        var tags = new TagList { { "outcome", outcome } };
        CheckoutAttempts.Add(1, tags);
        CheckoutDurationSeconds.Record(Math.Max(0.0, durationSeconds), tags);
    }

    public static void RecordInventoryContention(string reason)
    {
        InventoryContention.Add(1, new TagList { { "reason", reason } });
    }

    public static void RecordReservationCreated() => ReservationsCreated.Add(1);

    public static void RecordReservationConfirmed() => ReservationsConfirmed.Add(1);

    public static void RecordReservationExpired(int count = 1)
    {
        if (count > 0)
        {
            ReservationsExpired.Add(count);
        }
    }

    public static void RecordReservationReleased() => ReservationsReleased.Add(1);

    public static void RecordPaymentAttempt(string outcome)
    {
        PaymentAttempts.Add(1, new TagList { { "outcome", outcome } });
    }

    public static void RecordRefundDuration(string scope, double durationSeconds)
    {
        RefundDurationSeconds.Record(Math.Max(0.0, durationSeconds), new TagList { { "scope", scope } });
    }
}
