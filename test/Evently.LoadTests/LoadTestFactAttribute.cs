namespace Evently.LoadTests;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class LoadTestFactAttribute : FactAttribute
{
    public const string RunLiveLoadTestsEnvVar = "EVENTLY_RUN_LIVE_LOAD_TESTS";

    public LoadTestFactAttribute()
    {
        string? enabled = Environment.GetEnvironmentVariable(RunLiveLoadTestsEnvVar);

        if (!string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase))
        {
            Skip = $"Set {RunLiveLoadTestsEnvVar}=true to execute live NBomber load tests against a running Evently API.";
        }
    }
}
