using System.Globalization;
using System.Text;
using NBomber.Contracts.Stats;

namespace Evently.LoadTests;

public static class PerformanceBaselineEvaluator
{
    private const double ComparisonEpsilon = 1e-9;

    public static BaselineEvaluationResult Evaluate(
        string profileName,
        PerformanceBaseline baseline,
        ScenarioStats scenarioStats)
    {
        ArgumentNullException.ThrowIfNull(scenarioStats);

        long okRequestCount = scenarioStats.Ok.Request.Count;
        long failRequestCount = scenarioStats.Fail.Request.Count;
        long totalRequestCount = okRequestCount + failRequestCount;
        double errorRate = totalRequestCount > 0
            ? (double)failRequestCount / totalRequestCount
            : 0.0;

        var measurement = new PerformanceMeasurement(
            P50Ms: scenarioStats.Ok.Latency.Percent50,
            P95Ms: scenarioStats.Ok.Latency.Percent95,
            P99Ms: scenarioStats.Ok.Latency.Percent99,
            ErrorRate: errorRate,
            Rps: scenarioStats.Ok.Request.RPS);

        return Evaluate(profileName, baseline, measurement);
    }

    public static BaselineEvaluationResult Evaluate(
        string profileName,
        PerformanceBaseline baseline,
        PerformanceMeasurement actual)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileName);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(actual);

        ValidateBaseline(baseline);
        ValidateMeasurement(actual);

        var violations = new List<BaselineViolation>();

        CheckLatency("p50Ms", baseline.P50Ms, actual.P50Ms, baseline.MaxRegressionPercent, violations);
        CheckLatency("p95Ms", baseline.P95Ms, actual.P95Ms, baseline.MaxRegressionPercent, violations);
        CheckLatency("p99Ms", baseline.P99Ms, actual.P99Ms, baseline.MaxRegressionPercent, violations);
        CheckErrorRate(baseline.MaxErrorRate, actual.ErrorRate, violations);
        CheckThroughput(baseline.MinRps, actual.Rps, baseline.MaxRegressionPercent, violations);

        return new BaselineEvaluationResult(profileName, violations);
    }

    public static string FormatReport(BaselineEvaluationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var builder = new StringBuilder();
        builder.AppendLine(
            CultureInfo.InvariantCulture,
            $"### NBomber Performance Evaluation ({result.ProfileName})");
        builder.AppendLine();

        if (result.Passed)
        {
            builder.AppendLine("Status: **PASSED** (all metrics within configured regression budgets).");
            return builder.ToString();
        }

        builder.AppendLine(
            CultureInfo.InvariantCulture,
            $"Status: **FAILED** ({result.Violations.Count} violation(s) detected).");
        builder.AppendLine();
        builder.AppendLine("| Metric | Baseline | Allowed Limit | Actual | Delta % |");
        builder.AppendLine("| :--- | ---: | ---: | ---: | ---: |");

        foreach (BaselineViolation violation in result.Violations)
        {
            builder.AppendLine(
                CultureInfo.InvariantCulture,
                $"| `{violation.Metric}` | {violation.BaselineValue:F2} | {violation.AllowedLimit:F2} | {violation.ActualValue:F2} | {violation.RegressionPercent:+0.0;-0.0;0.0}% |");
        }

        return builder.ToString();
    }

    private static void ValidateBaseline(PerformanceBaseline baseline)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.P50Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.P95Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.P99Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.MaxErrorRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(baseline.MaxErrorRate, 1.0);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.MinRps);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline.MaxRegressionPercent);
    }

    private static void ValidateMeasurement(PerformanceMeasurement actual)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(actual.P50Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(actual.P95Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(actual.P99Ms);
        ArgumentOutOfRangeException.ThrowIfNegative(actual.ErrorRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(actual.ErrorRate, 1.0);
        ArgumentOutOfRangeException.ThrowIfNegative(actual.Rps);
    }

    private static void CheckLatency(
        string metricName,
        double baselineMs,
        double actualMs,
        double maxRegressionPercent,
        List<BaselineViolation> violations)
    {
        double allowedLimit = baselineMs * (1.0 + maxRegressionPercent / 100.0);

        if (actualMs <= allowedLimit + ComparisonEpsilon)
        {
            return;
        }

        double regressionPercent = baselineMs > 0.0
            ? (actualMs - baselineMs) / baselineMs * 100.0
            : 100.0;

        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"{metricName} regressed to {actualMs:F1} ms (baseline {baselineMs:F1} ms, max allowed {allowedLimit:F1} ms, +{regressionPercent:F1}%).");

        violations.Add(new BaselineViolation(
            metricName,
            baselineMs,
            allowedLimit,
            actualMs,
            regressionPercent,
            message));
    }

    private static void CheckErrorRate(
        double maxErrorRate,
        double actualErrorRate,
        List<BaselineViolation> violations)
    {
        if (actualErrorRate <= maxErrorRate + ComparisonEpsilon)
        {
            return;
        }

        double deltaPercent = maxErrorRate > 0.0
            ? (actualErrorRate - maxErrorRate) / maxErrorRate * 100.0
            : 100.0;

        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"errorRate exceeded budget at {actualErrorRate * 100.0:F2}% (max allowed {maxErrorRate * 100.0:F2}%).");

        violations.Add(new BaselineViolation(
            "errorRate",
            maxErrorRate,
            maxErrorRate,
            actualErrorRate,
            deltaPercent,
            message));
    }

    private static void CheckThroughput(
        double minRps,
        double actualRps,
        double maxRegressionPercent,
        List<BaselineViolation> violations)
    {
        if (minRps <= 0.0)
        {
            return;
        }

        double minAllowedRps = minRps * (1.0 - maxRegressionPercent / 100.0);

        if (actualRps + ComparisonEpsilon >= minAllowedRps)
        {
            return;
        }

        double deltaPercent = (actualRps - minRps) / minRps * 100.0;

        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"rps dropped to {actualRps:F2} req/s (baseline {minRps:F2} req/s, min allowed {minAllowedRps:F2} req/s, {deltaPercent:F1}%).");

        violations.Add(new BaselineViolation(
            "rps",
            minRps,
            minAllowedRps,
            actualRps,
            deltaPercent,
            message));
    }
}
