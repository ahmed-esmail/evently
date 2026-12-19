using Evently.Common.Application.Data;
using Evently.Common.Application.MultiTenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Evently.Common.Infrastructure.MultiTenancy;

public static class MultiTenancyServiceCollectionExtensions
{
    public static IServiceCollection AddMultiTenancy(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        IConfigurationSection section = configuration.GetSection(TenantOptions.SectionName);
        services.Configure<TenantOptions>(options =>
        {
            if (section.GetSection(nameof(TenantOptions.ExcludedPaths)).Exists())
            {
                options.ExcludedPaths = [];
            }

            section.Bind(options);
        });

        services.TryAddSingleton<AsyncLocalTenantContext>();
        services.TryAddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.TryAddSingleton<ITenantContextSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        services.TryAddSingleton<TenantConnectionInterceptor>();
        services.TryAddSingleton<TenantSaveChangesInterceptor>();

        bool hasDbConnectionFactory = services.Any(
            descriptor => descriptor.ServiceType == typeof(IDbConnectionFactory));
        bool isAlreadyDecorated = services.Any(
            descriptor => descriptor.ServiceType == typeof(TenantDbConnectionFactoryDecoratedMarker));

        if (hasDbConnectionFactory && !isAlreadyDecorated)
        {
            services.Decorate<IDbConnectionFactory, TenantAwareDbConnectionFactory>();
            services.AddSingleton<TenantDbConnectionFactoryDecoratedMarker>();
        }

        return services;
    }

    private sealed class TenantDbConnectionFactoryDecoratedMarker;
}
