using FluentAssertions;
using NBomber.Contracts;

namespace Evently.LoadTests;

public sealed class PerformanceBaselineEvaluatorTests
{
    private static readonly string[] ExpectedProfiles = ["smoke", "load", "stress", "spike"];
    private static readonly string[] ExpectedRoutes =
        ["/health/ready", "/events/search", "/categories", "/users/register", "/orders", "/reservations", "/reservations/{id}/confirm"];
    private static readonly string[] ExpectedLatencyMetrics = ["p50Ms", "p95Ms", "p99Ms"];

    private static readonly PerformanceBaseline StandardBaseline = new(
        P50Ms: 100.0,
        P95Ms: 250.0,
        P99Ms: 500.0,
        MaxErrorRate: 0.01,
        MinRps: 20.0,
        MaxRegressionPercent: 15.0);

    [Fact]
    public void LoadDefault_ShouldLoadAllProfilesAndKeyRoutes()
    {
        PerformanceBaselineFile baselines = PerformanceBaselineLoader.LoadDefault();

        baselines.SchemaVersion.Should().NotBeNullOrWhiteSpace();
        baselines.Profiles.Keys.Should().Contain(ExpectedProfiles);
        baselines.Routes.Keys.Should().Contain(ExpectedRoutes);

        foreach (PerformanceBaseline baseline in baselines.Profiles.Values.Concat(baselines.Routes.Values))
        {
            baseline.P50Ms.Should().BeGreaterThan(0);
            baseline.P95Ms.Should().BeGreaterThanOrEqualTo(baseline.P50Ms);
            baseline.P99Ms.Should().BeGreaterThanOrEqualTo(baseline.P95Ms);
            baseline.MaxErrorRate.Should().BeInRange(0.0, 1.0);
            baseline.MinRps.Should().BeGreaterThan(0);
            baseline.MaxRegressionPercent.Should().BeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public void Evaluate_ShouldPass_WhenMetricsMeetOrBeatBaseline()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 95.0,
            P95Ms: 240.0,
            P99Ms: 480.0,
            ErrorRate: 0.005,
            Rps: 25.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("load", StandardBaseline, actual);

        result.Passed.Should().BeTrue();
        result.Violations.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_ShouldPass_WhenMetricsAreWithinRegressionTolerance()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 115.0,
            P95Ms: 287.5,
            P99Ms: 575.0,
            ErrorRate: 0.01,
            Rps: 17.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("load", StandardBaseline, actual);

        result.Passed.Should().BeTrue();
        result.Violations.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_ShouldFail_WhenLatencyPercentilesRegressBeyondBudget()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 120.0,
            P95Ms: 310.0,
            P99Ms: 650.0,
            ErrorRate: 0.002,
            Rps: 24.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("load", StandardBaseline, actual);

        result.Passed.Should().BeFalse();
        result.Violations.Select(v => v.Metric).Should().BeEquivalentTo(ExpectedLatencyMetrics);
    }

    [Fact]
    public void Evaluate_ShouldFail_WhenErrorRateExceedsMaximum()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 90.0,
            P95Ms: 200.0,
            P99Ms: 400.0,
            ErrorRate: 0.025,
            Rps: 25.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("load", StandardBaseline, actual);

        result.Passed.Should().BeFalse();
        result.Violations.Should().ContainSingle(v => v.Metric == "errorRate");
    }

    [Fact]
    public void Evaluate_ShouldFail_WhenThroughputDropsBelowTolerance()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 90.0,
            P95Ms: 200.0,
            P99Ms: 400.0,
            ErrorRate: 0.001,
            Rps: 12.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("load", StandardBaseline, actual);

        result.Passed.Should().BeFalse();
        result.Violations.Should().ContainSingle(v => v.Metric == "rps");
    }

    [Fact]
    public void FormatReport_ShouldIncludeMarkdownTable_WhenViolationsExist()
    {
        var actual = new PerformanceMeasurement(
            P50Ms: 150.0,
            P95Ms: 400.0,
            P99Ms: 700.0,
            ErrorRate: 0.05,
            Rps: 10.0);

        BaselineEvaluationResult result = PerformanceBaselineEvaluator.Evaluate("stress", StandardBaseline, actual);
        string report = PerformanceBaselineEvaluator.FormatReport(result);

        report.Should().Contain("FAILED");
        report.Should().Contain("| `p95Ms` |");
        report.Should().Contain("| `errorRate` |");
        report.Should().Contain("| `rps` |");
    }

    [Fact]
    public void ScenarioFactories_ShouldConstructValidNBomberScenarios()
    {
        var baseUri = new Uri("http://localhost:5000/");
        using var httpClient = new HttpClient();
        var duration = TimeSpan.FromSeconds(5);

        ScenarioProps health = EventlyLoadScenarios.BuildHealthReadinessScenario(baseUri, "1", httpClient, duration);
        ScenarioProps search = EventlyLoadScenarios.BuildEventsCatalogSearchScenario(baseUri, "1", null, httpClient, duration);
        ScenarioProps orders = EventlyLoadScenarios.BuildIdempotentOrderStressScenario(baseUri, "1", "token", httpClient, duration);

        health.ScenarioName.Should().Be(EventlyLoadScenarios.HealthReadinessScenarioName);
        search.ScenarioName.Should().Be(EventlyLoadScenarios.EventsCatalogSearchScenarioName);
        orders.ScenarioName.Should().Be(EventlyLoadScenarios.IdempotentOrderStressScenarioName);
    }

    [Fact]
    public void LoadFromFile_ShouldThrowFileNotFoundException_WhenPathDoesNotExist()
    {
        Action act = () => PerformanceBaselineLoader.LoadFromFile("non-existent-baselines-file.json");

        act.Should().Throw<FileNotFoundException>();
    }
}
