namespace Evently.Api.Extensions;

internal static class CorsExtensions
{
    internal const string DefaultPolicyName = "EventlyCorsPolicy";

    internal static IServiceCollection AddApiCors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        string[] allowedOrigins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        services.AddCors(options =>
        {
            options.AddPolicy(DefaultPolicyName, policy =>
            {
                if (allowedOrigins.Length > 0)
                {
                    policy
                        .WithOrigins(allowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .AllowCredentials()
                        .WithExposedHeaders(
                            "X-Correlation-Id",
                            "X-Trace-Id",
                            "X-Idempotent-Replayed",
                            "Retry-After");
                }
            });
        });

        return services;
    }
}
