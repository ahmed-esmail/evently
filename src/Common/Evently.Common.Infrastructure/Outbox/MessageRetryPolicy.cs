using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Evently.Common.Infrastructure.Outbox;

public static partial class MessageRetryPolicy
{
    public const int DefaultMaxRetryAttempts = 3;
    public const int DefaultBaseDelaySeconds = 5;
    public const int DefaultMaxDelaySeconds = 300;
    public const double DefaultJitterFactor = 0.2;

    public static RetryOutcome Evaluate(
        string? previousError,
        Exception? exception,
        DateTime utcNow,
        int maxRetryAttempts = DefaultMaxRetryAttempts,
        TimeSpan? baseDelay = null,
        TimeSpan? maxDelay = null,
        double? jitterSample = null)
    {
        if (exception is null)
        {
            return new RetryOutcome(utcNow, null, 0, false, null);
        }

        int attempts = ParseAttemptCount(previousError) + 1;
        int effectiveMax = Math.Max(1, maxRetryAttempts);

        if (attempts < effectiveMax)
        {
            TimeSpan delay = ComputeBackoffDelay(
                attempts,
                baseDelay ?? TimeSpan.FromSeconds(DefaultBaseDelaySeconds),
                maxDelay ?? TimeSpan.FromSeconds(DefaultMaxDelaySeconds),
                jitterSample);

            string retryError = $"[attempt {attempts}/{effectiveMax}] {exception}";
            return new RetryOutcome(null, retryError, attempts, false, utcNow.Add(delay));
        }

        string deadLetterError = $"[dead-lettered after {attempts} attempts] {exception}";
        return new RetryOutcome(utcNow, deadLetterError, attempts, true, null);
    }

    public static TimeSpan ComputeBackoffDelay(
        int attempt,
        TimeSpan baseDelay,
        TimeSpan maxDelay,
        double? jitterSample = null)
    {
        double baseSeconds = Math.Max(0.1, baseDelay.TotalSeconds);
        double maxSeconds = Math.Max(baseSeconds, maxDelay.TotalSeconds);
        int exponent = Math.Clamp(attempt - 1, 0, 16);
        double cappedSeconds = Math.Min(maxSeconds, baseSeconds * Math.Pow(2, exponent));

        double sample = jitterSample.HasValue
            ? Math.Clamp(jitterSample.Value, 0.0, 1.0)
            : RandomNumberGenerator.GetInt32(0, 1000) / 1000.0;

        double withJitterSeconds = cappedSeconds * (1.0 + sample * DefaultJitterFactor);
        return TimeSpan.FromSeconds(withJitterSeconds);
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
        bool IsDeadLettered,
        DateTime? NextRetryAtUtc = null);
}
