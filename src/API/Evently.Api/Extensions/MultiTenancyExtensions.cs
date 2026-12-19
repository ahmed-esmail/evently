using Evently.Api.Middleware;
using Evently.Common.Infrastructure.MultiTenancy;

namespace Evently.Api.Extensions;

internal static class MultiTenancyExtensions
{
    internal static IServiceCollection AddApiMultiTenancy(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddMultiTenancy(configuration);

        return services;
    }

    internal static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app)
    {
        app.UseMiddleware<TenantResolutionMiddleware>();

        return app;
    }
}
