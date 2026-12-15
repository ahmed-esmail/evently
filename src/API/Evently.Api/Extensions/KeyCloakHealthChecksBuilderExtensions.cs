using Evently.Common.Infrastructure.Configuration;

namespace Evently.Api.Extensions;

internal static class KeyCloakHealthChecksBuilderExtensions
{
    private const string KeyCloakHealthCheck = "KeyCloak";
    private const string KeyCloakHealthUrl = "KeyCloak:HealthUrl";

    internal static IHealthChecksBuilder AddKeyCloak(
        this IHealthChecksBuilder builder,
        Uri healthUri,
        IEnumerable<string>? tags = null)
    {
        builder.AddUrlGroup(healthUri, HttpMethod.Get, KeyCloakHealthCheck, tags: tags);

        return builder;
    }

    internal static Uri GetKeyCloakHealthUrl(this IConfiguration configuration)
    {
        return new Uri(configuration.GetValueOrThrow<string>(KeyCloakHealthUrl));
    }
}
