namespace Evently.Modules.Ticketing.Application.Reservations;

public sealed class ReservationOptions
{
    public const string SectionName = "Ticketing:Reservations";

    public int ExpirationMinutes { get; init; } = 10;

    public int CleanupIntervalInSeconds { get; init; } = 30;

    public int CleanupBatchSize { get; init; } = 100;

    public int ReconciliationIntervalInSeconds { get; init; } = 30;

    public int PaymentPendingGraceSeconds { get; init; } = 60;

    public int PaymentTimeoutSeconds { get; init; } = 30;
}
