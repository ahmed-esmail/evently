using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Evently.Common.Application.Caching;
using Evently.Common.Application.MultiTenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Evently.Common.Presentation.Filters;

public sealed class IdempotencyFilter(
    int cacheDurationInMinutes = IdempotencyFilter.DefaultCacheDurationInMinutes,
    bool required = false)
    : IEndpointFilter
{
    public const string IdempotencyKeyHeaderName = "X-Idempotency-Key";
    public const string IdempotentReplayedHeaderName = "X-Idempotent-Replayed";
    public const int DefaultCacheDurationInMinutes = 60;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> InFlightLocks = new(StringComparer.Ordinal);

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        HttpContext httpContext = context.HttpContext;
        bool hasHeader = httpContext.Request.Headers.TryGetValue(
            IdempotencyKeyHeaderName,
            out StringValues rawKey);

        if (!hasHeader)
        {
            if (!required)
            {
                return await next(context);
            }

            return Microsoft.AspNetCore.Http.Results.Problem(
                title: "Idempotency.MissingKey",
                detail: $"The '{IdempotencyKeyHeaderName}' header is required for this endpoint.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!Guid.TryParse(rawKey, out Guid idempotencyKey) || idempotencyKey == Guid.Empty)
        {
            return Microsoft.AspNetCore.Http.Results.Problem(
                title: "Idempotency.InvalidKey",
                detail: $"The '{IdempotencyKeyHeaderName}' header must be a valid non-empty GUID.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        ICacheService cacheService = httpContext.RequestServices.GetRequiredService<ICacheService>();
        string cacheKey = BuildCacheKey(httpContext, idempotencyKey);
        string requestHash = await ComputeRequestBodyHashAsync(httpContext.Request, httpContext.RequestAborted);

        IdempotentResponse? existingResponse = await cacheService.GetAsync<IdempotentResponse>(
            cacheKey,
            httpContext.RequestAborted);

        if (existingResponse is not null)
        {
            return BuildReplayResult(httpContext, existingResponse, requestHash);
        }

        SemaphoreSlim keyLock = InFlightLocks.GetOrAdd(cacheKey, static _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(httpContext.RequestAborted);
        try
        {
            IdempotentResponse? cachedResponse = await cacheService.GetAsync<IdempotentResponse>(
                cacheKey,
                httpContext.RequestAborted);

            if (cachedResponse is not null)
            {
                return BuildReplayResult(httpContext, cachedResponse, requestHash);
            }

            object? result = await next(context);

            if (result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusCodeResult)
            {
                int statusCode = statusCodeResult.StatusCode.Value;
                object? value = result is IValueHttpResult valueResult ? valueResult.Value : null;
                string? location = httpContext.Response.Headers.Location.FirstOrDefault();

                await cacheService.SetAsync(
                    cacheKey,
                    new IdempotentResponse(statusCode, value, requestHash, location),
                    TimeSpan.FromMinutes(cacheDurationInMinutes),
                    CancellationToken.None);
            }

            return result;
        }
        finally
        {
            keyLock.Release();
            if (keyLock.CurrentCount == 1)
            {
                InFlightLocks.TryRemove(new KeyValuePair<string, SemaphoreSlim>(cacheKey, keyLock));
            }
        }
    }

    private static string BuildCacheKey(HttpContext httpContext, Guid idempotencyKey)
    {
        ITenantContext? tenantContext = httpContext.RequestServices.GetService<ITenantContext>();
        string tenantSegment = tenantContext?.HasTenant == true ? tenantContext.TenantId! : "global";

        string userSegment = httpContext.User.FindFirst("sub")?.Value
            ?? httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? "anonymous";

        return $"idempotency:{tenantSegment}:{userSegment}:{httpContext.Request.Method}:{httpContext.Request.Path}:{idempotencyKey:N}";
    }

    private static async Task<string> ComputeRequestBodyHashAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Body is null || !request.Body.CanRead)
        {
            return string.Empty;
        }

        if (!request.Body.CanSeek)
        {
            request.EnableBuffering();
        }

        long originalPosition = request.Body.Position;
        request.Body.Position = 0;

        byte[] hashBytes = await SHA256.HashDataAsync(request.Body, cancellationToken);

        request.Body.Position = originalPosition;

        return Convert.ToHexString(hashBytes);
    }

    private static IResult BuildReplayResult(
        HttpContext httpContext,
        IdempotentResponse cachedResponse,
        string requestHash)
    {
        if (!string.IsNullOrEmpty(cachedResponse.RequestHash) &&
            !string.Equals(cachedResponse.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return Microsoft.AspNetCore.Http.Results.Problem(
                title: "Idempotency.PayloadMismatch",
                detail: $"The '{IdempotencyKeyHeaderName}' header was already used with a different request payload.",
                statusCode: StatusCodes.Status409Conflict);
        }

        httpContext.Response.Headers.TryAdd(IdempotentReplayedHeaderName, "true");

        if (!string.IsNullOrWhiteSpace(cachedResponse.Location))
        {
            httpContext.Response.Headers.Location = cachedResponse.Location;
        }

        return cachedResponse.Value is null
            ? Microsoft.AspNetCore.Http.Results.StatusCode(cachedResponse.StatusCode)
            : Microsoft.AspNetCore.Http.Results.Json(cachedResponse.Value, statusCode: cachedResponse.StatusCode);
    }

    public sealed record IdempotentResponse(
        int StatusCode,
        object? Value,
        string? RequestHash = null,
        string? Location = null);
}

public static class IdempotencyEndpointExtensions
{
    public static RouteHandlerBuilder WithIdempotency(
        this RouteHandlerBuilder builder,
        int cacheDurationInMinutes = IdempotencyFilter.DefaultCacheDurationInMinutes,
        bool required = false)
    {
        return builder.AddEndpointFilter(new IdempotencyFilter(cacheDurationInMinutes, required));
    }
}
