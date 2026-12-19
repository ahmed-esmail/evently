using System.Text.Json;

namespace Evently.LoadTests;

public sealed record PerformanceBaselineFile(
    string SchemaVersion,
    IReadOnlyDictionary<string, PerformanceBaseline> Profiles,
    IReadOnlyDictionary<string, PerformanceBaseline> Routes);

public sealed record PerformanceBaseline(
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double MaxErrorRate,
    double MinRps,
    double MaxRegressionPercent);

public sealed record PerformanceMeasurement(
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double ErrorRate,
    double Rps);

public sealed record BaselineViolation(
    string Metric,
    double BaselineValue,
    double AllowedLimit,
    double ActualValue,
    double RegressionPercent,
    string Message);

public sealed record BaselineEvaluationResult(
    string ProfileName,
    IReadOnlyList<BaselineViolation> Violations)
{
    public bool Passed => Violations.Count == 0;
}

public static class PerformanceBaselineLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static PerformanceBaselineFile LoadDefault()
    {
        string defaultPath = Path.Combine(AppContext.BaseDirectory, "baselines.json");
        return LoadFromFile(defaultPath);
    }

    public static PerformanceBaselineFile LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                $"Performance baselines file not found at '{filePath}'.",
                filePath);
        }

        string json = File.ReadAllText(filePath);
        PerformanceBaselineFile? file = JsonSerializer.Deserialize<PerformanceBaselineFile>(
            json,
            SerializerOptions);

        return file ?? throw new InvalidOperationException(
            $"Failed to deserialize performance baselines from '{filePath}'.");
    }
}
