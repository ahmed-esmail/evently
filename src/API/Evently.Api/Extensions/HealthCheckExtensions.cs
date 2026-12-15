using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Evently.Api.Extensions;

internal static class HealthCheckExtensions
{
    private const string ReadyTag = "ready";

    internal static IServiceCollection AddApiHealthChecks(
        this IServiceCollection services,
        string databaseConnectionString,
        string redisConnectionString,
        Uri keyCloakHealthUrl)
    {
        services.AddHealthChecks()
            .AddNpgSql(databaseConnectionString, tags: [ReadyTag])
            .AddRedis(redisConnectionString, tags: [ReadyTag])
            .AddKeyCloak(keyCloakHealthUrl, tags: [ReadyTag]);

        return services;
    }

    internal static IEndpointRouteBuilder MapApiHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("health", new HealthCheckOptions
        {
            ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
        });

        endpoints.MapHealthChecks("health/live", new HealthCheckOptions
        {
            Predicate = _ => false
        });

        endpoints.MapHealthChecks("health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
            ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
        });

        return endpoints;
    }
}
