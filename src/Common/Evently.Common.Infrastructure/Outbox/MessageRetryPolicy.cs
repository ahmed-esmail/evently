using System.Globalization;
using System.Text.RegularExpressions;

namespace Evently.Common.Infrastructure.Outbox;

public static partial class MessageRetryPolicy
{
    public const int DefaultMaxRetryAttempts = 3;

    public static RetryOutcome Evaluate(
        string? previousError,
        Exception? exception,
        DateTime utcNow,
        int maxRetryAttempts = DefaultMaxRetryAttempts)
    {
        if (exception is null)
        {
            return new RetryOutcome(utcNow, null, 0, false);
        }

        int attempts = ParseAttemptCount(previousError) + 1;
        int effectiveMax = Math.Max(1, maxRetryAttempts);

        if (attempts < effectiveMax)
        {
            string retryError = $"[attempt {attempts}/{effectiveMax}] {exception}";
            return new RetryOutcome(null, retryError, attempts, false);
        }

        string deadLetterError = $"[dead-lettered after {attempts} attempts] {exception}";
        return new RetryOutcome(utcNow, deadLetterError, attempts, true);
    }

    internal static int ParseAttemptCount(string? previousError)
    {
        if (string.IsNullOrWhiteSpace(previousError))
        {
            return 0;
        }

        Match match = AttemptPrefixRegex().Match(previousError);
        if (match.Success &&
            int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int attempt))
        {
            return attempt;
        }

        return 0;
    }

    [GeneratedRegex(@"^\[attempt (\d+)/\d+\]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
    private static partial Regex AttemptPrefixRegex();

    public sealed record RetryOutcome(
        DateTime? ProcessedOnUtc,
        string? Error,
        int AttemptCount,
        bool IsDeadLettered);
}
