using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace Evently.Api.Extensions;

internal static class PerformanceExtensions
{
    private const int DefaultShutdownTimeoutSeconds = 30;

    internal static IServiceCollection AddApiResponseCompression(this IServiceCollection services)
    {
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = false;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat([
                "application/json",
                "application/problem+json"
            ]);
        });

        services.Configure<BrotliCompressionProviderOptions>(options =>
            options.Level = CompressionLevel.Fastest);

        services.Configure<GzipCompressionProviderOptions>(options =>
            options.Level = CompressionLevel.Fastest);

        return services;
    }

    internal static IServiceCollection AddGracefulShutdown(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        int timeoutSeconds = configuration.GetValue("Host:ShutdownTimeoutSeconds", DefaultShutdownTimeoutSeconds);

        services.Configure<HostOptions>(options =>
            options.ShutdownTimeout = TimeSpan.FromSeconds(timeoutSeconds));

        return services;
    }
}
