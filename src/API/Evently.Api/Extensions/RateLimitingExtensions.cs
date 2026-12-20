using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Evently.Api.Extensions;

internal static class RateLimitingExtensions
{
    private const int DefaultPermitLimit = 100;
    private const int DefaultWindowSeconds = 60;
    private const int DefaultQueueLimit = 0;
    private const int DefaultSegmentsPerWindow = 4;

    internal static IServiceCollection AddApiRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        int permitLimit = configuration.GetValue("RateLimiting:PermitLimit", DefaultPermitLimit);
        int windowSeconds = configuration.GetValue("RateLimiting:WindowInSeconds", DefaultWindowSeconds);
        int queueLimit = configuration.GetValue("RateLimiting:QueueLimit", DefaultQueueLimit);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                {
                    int retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    context.HttpContext.Response.Headers.RetryAfter =
                        retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                }

                var problemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Type = "https://datatracker.ietf.org/doc/html/rfc6585#section-4",
                    Title = "Too Many Requests",
                    Detail = "Rate limit exceeded. Please try again later.",
                    Instance = context.HttpContext.Request.Path
                };

                problemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

                string? traceId = Activity.Current?.TraceId.ToString();
                if (!string.IsNullOrWhiteSpace(traceId))
                {
                    problemDetails.Extensions["traceId"] = traceId;
                }

                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.HttpContext.Response.WriteAsJsonAsync(
                    problemDetails,
                    options: null,
                    contentType: "application/problem+json",
                    cancellationToken: cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                if (httpContext.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                {
                    return RateLimitPartition.GetNoLimiter("health");
                }

                string clientKey = ResolveClientKey(httpContext);

                return RateLimitPartition.GetSlidingWindowLimiter(
                    partitionKey: clientKey,
                    factory: _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromSeconds(windowSeconds),
                        SegmentsPerWindow = DefaultSegmentsPerWindow,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = queueLimit,
                        AutoReplenishment = true
                    });
            });
        });

        return services;
    }

    private static string ResolveClientKey(HttpContext httpContext)
    {
        ITenantContext? tenantContext = httpContext.RequestServices.GetService<ITenantContext>();
        string tenantPrefix = tenantContext?.HasTenant == true
            ? $"tenant:{tenantContext.TenantId}:"
            : string.Empty;

        string subject = httpContext.User.FindFirst(CustomClaims.Sub)?.Value
            ?? httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? httpContext.User.Identity?.Name
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return $"{tenantPrefix}{subject}";
    }
}
