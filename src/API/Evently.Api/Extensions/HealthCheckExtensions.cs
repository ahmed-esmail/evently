using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using StackExchange.Redis;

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
        IHealthChecksBuilder healthChecks = services.AddHealthChecks()
            .AddNpgSql(databaseConnectionString, tags: [ReadyTag])
            .AddKeyCloak(keyCloakHealthUrl, tags: [ReadyTag]);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IConnectionMultiplexer)))
        {
            healthChecks.AddRedis(
                sp => sp.GetRequiredService<IConnectionMultiplexer>(),
                tags: [ReadyTag]);
        }
        else
        {
            healthChecks.AddRedis(redisConnectionString, tags: [ReadyTag]);
        }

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
