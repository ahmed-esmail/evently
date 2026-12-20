using System.Globalization;
using FluentAssertions;
using NBomber.Contracts;
using NBomber.Contracts.Stats;
using NBomber.CSharp;
using NBomber.Http.CSharp;

namespace Evently.LoadTests;

[Trait("Category", "Load")]
public sealed class EventlyLoadScenarios
{
    public const string HealthReadinessScenarioName = "evently_health_readiness";
    public const string EventsCatalogSearchScenarioName = "evently_events_catalog_search";
    public const string IdempotentOrderStressScenarioName = "evently_idempotent_order_stress";

    private static readonly ReportFormat[] ReportFormats = [ReportFormat.Html, ReportFormat.Md];

    [LoadTestFact]
    public void HealthReadiness_ShouldMeetBaseline()
    {
        Uri baseUri = ResolveBaseUri();
        string apiVersion = ResolveApiVersion();
        TimeSpan duration = ResolveDuration(TimeSpan.FromSeconds(20));

        using HttpClient httpClient = Http.CreateDefaultClient();

        ScenarioProps scenario = BuildHealthReadinessScenario(baseUri, apiVersion, httpClient, duration);
        NodeStats nodeStats = RunScenario(scenario);
        ScenarioStats scenarioStats = nodeStats.ScenarioStats.Get(HealthReadinessScenarioName);

        PerformanceBaselineFile baselines = PerformanceBaselineLoader.LoadDefault();
        PerformanceBaseline baseline = baselines.Routes["/health/ready"];

        BaselineEvaluationResult evaluation = PerformanceBaselineEvaluator.Evaluate(
            HealthReadinessScenarioName,
            baseline,
            scenarioStats);

        evaluation.Passed.Should().BeTrue(PerformanceBaselineEvaluator.FormatReport(evaluation));
    }

    [LoadTestFact]
    public void EventsCatalogSearch_ShouldMeetBaseline()
    {
        Uri baseUri = ResolveBaseUri();
        string apiVersion = ResolveApiVersion();
        string? authToken = Environment.GetEnvironmentVariable("EVENTLY_AUTH_TOKEN");
        TimeSpan duration = ResolveDuration(TimeSpan.FromSeconds(30));

        using HttpClient httpClient = Http.CreateDefaultClient();

        ScenarioProps scenario = BuildEventsCatalogSearchScenario(
            baseUri,
            apiVersion,
            authToken,
            httpClient,
            duration);

        NodeStats nodeStats = RunScenario(scenario);
        ScenarioStats scenarioStats = nodeStats.ScenarioStats.Get(EventsCatalogSearchScenarioName);

        PerformanceBaselineFile baselines = PerformanceBaselineLoader.LoadDefault();
        PerformanceBaseline baseline = baselines.Routes["/events/search"];

        BaselineEvaluationResult evaluation = PerformanceBaselineEvaluator.Evaluate(
            EventsCatalogSearchScenarioName,
            baseline,
            scenarioStats);

        evaluation.Passed.Should().BeTrue(PerformanceBaselineEvaluator.FormatReport(evaluation));
    }

    [LoadTestFact]
    public void IdempotentOrderStress_ShouldMeetBaseline()
    {
        Uri baseUri = ResolveBaseUri();
        string apiVersion = ResolveApiVersion();
        string? authToken = Environment.GetEnvironmentVariable("EVENTLY_AUTH_TOKEN");
        TimeSpan duration = ResolveDuration(TimeSpan.FromSeconds(30));

        using HttpClient httpClient = Http.CreateDefaultClient();

        ScenarioProps scenario = BuildIdempotentOrderStressScenario(
            baseUri,
            apiVersion,
            authToken,
            httpClient,
            duration);

        NodeStats nodeStats = RunScenario(scenario);
        ScenarioStats scenarioStats = nodeStats.ScenarioStats.Get(IdempotentOrderStressScenarioName);

        PerformanceBaselineFile baselines = PerformanceBaselineLoader.LoadDefault();
        PerformanceBaseline baseline = baselines.Routes["/orders"];

        BaselineEvaluationResult evaluation = PerformanceBaselineEvaluator.Evaluate(
            IdempotentOrderStressScenarioName,
            baseline,
            scenarioStats);

        evaluation.Passed.Should().BeTrue(PerformanceBaselineEvaluator.FormatReport(evaluation));
    }

    public static ScenarioProps BuildHealthReadinessScenario(
        Uri baseUri,
        string apiVersion,
        HttpClient httpClient,
        TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiVersion);
        ArgumentNullException.ThrowIfNull(httpClient);

        string requestUrl = new Uri(baseUri, "health/ready").ToString();

        return Scenario.Create(HealthReadinessScenarioName, async _ =>
            {
                using HttpRequestMessage request = Http.CreateRequest("GET", requestUrl);
                request
                    .WithHeader("Accept", "application/json")
                    .WithHeader("X-Api-Version", apiVersion);

                return await httpClient.SendRequest(request);
            })
            .WithoutWarmUp()
            .WithLoadSimulations(
                Simulation.Inject(rate: 10, interval: TimeSpan.FromSeconds(1), during: duration));
    }

    public static ScenarioProps BuildEventsCatalogSearchScenario(
        Uri baseUri,
        string apiVersion,
        string? authToken,
        HttpClient httpClient,
        TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiVersion);
        ArgumentNullException.ThrowIfNull(httpClient);

        string requestUrl = new Uri(baseUri, "events/search?page=1&pageSize=15").ToString();

        return Scenario.Create(EventsCatalogSearchScenarioName, async _ =>
            {
                using HttpRequestMessage request = Http.CreateRequest("GET", requestUrl);
                request
                    .WithHeader("Accept", "application/json")
                    .WithHeader("X-Api-Version", apiVersion);

                if (!string.IsNullOrWhiteSpace(authToken))
                {
                    request.WithHeader("Authorization", $"Bearer {authToken}");
                }

                return await httpClient.SendRequest(request);
            })
            .WithWarmUpDuration(TimeSpan.FromSeconds(5))
            .WithLoadSimulations(
                Simulation.RampingInject(rate: 25, interval: TimeSpan.FromSeconds(1), during: duration));
    }

    public static ScenarioProps BuildIdempotentOrderStressScenario(
        Uri baseUri,
        string apiVersion,
        string? authToken,
        HttpClient httpClient,
        TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiVersion);
        ArgumentNullException.ThrowIfNull(httpClient);

        string requestUrl = new Uri(baseUri, "orders").ToString();
        string sharedReplayKey = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

        return Scenario.Create(IdempotentOrderStressScenarioName, async context =>
            {
                string idempotencyKey = context.InvocationNumber % 4 == 0
                    ? sharedReplayKey
                    : Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

                using HttpRequestMessage request = Http.CreateRequest("POST", requestUrl);
                _ = request
                    .WithHeader("Accept", "application/json")
                    .WithHeader("X-Api-Version", apiVersion)
                    .WithHeader("X-Idempotency-Key", idempotencyKey);

                if (!string.IsNullOrWhiteSpace(authToken))
                {
                    request.WithHeader("Authorization", $"Bearer {authToken}");
                }

                return await httpClient.SendRequest(request);
            })
            .WithWarmUpDuration(TimeSpan.FromSeconds(5))
            .WithLoadSimulations(
                Simulation.RampingInject(rate: 15, interval: TimeSpan.FromSeconds(1), during: duration));
    }

    private static NodeStats RunScenario(ScenarioProps scenario)
    {
        string reportFolder = Environment.GetEnvironmentVariable("EVENTLY_NBOMBER_REPORT_FOLDER")
            ?? Path.Combine("reports", "nbomber");

        return NBomberRunner
            .RegisterScenarios(scenario)
            .WithReportFolder(reportFolder)
            .WithReportFormats(ReportFormats)
            .Run();
    }

    private static Uri ResolveBaseUri()
    {
        string raw = Environment.GetEnvironmentVariable("EVENTLY_BASE_URL") ?? "http://localhost:5000";
        string normalized = raw.EndsWith('/') ? raw : $"{raw}/";
        return new Uri(normalized, UriKind.Absolute);
    }

    private static string ResolveApiVersion()
    {
        return Environment.GetEnvironmentVariable("EVENTLY_API_VERSION") ?? "1";
    }

    private static TimeSpan ResolveDuration(TimeSpan fallback)
    {
        string? rawSeconds = Environment.GetEnvironmentVariable("EVENTLY_LOAD_DURATION_SECONDS");

        if (int.TryParse(rawSeconds, CultureInfo.InvariantCulture, out int seconds) && seconds > 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }

        return fallback;
    }
}
