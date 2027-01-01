using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Evently.Common.Application.Caching;
using Evently.Common.Application.Idempotency;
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

    private static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan InProgressPollDelay = TimeSpan.FromMilliseconds(50);
    private const int MaxInProgressPollAttempts = 10;

    private static readonly Meter Meter = new("Evently.Idempotency", "1.0.0");
    private static readonly Counter<long> IdempotencyOutcomes = Meter.CreateCounter<long>(
        "evently.idempotency.outcomes",
        unit: "{request}",
        description: "Idempotency filter outcomes across API endpoints.");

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

        IIdempotencyContext? idempotencyContext = httpContext.RequestServices.GetService<IIdempotencyContext>();
        idempotencyContext?.SetIdempotencyKey(idempotencyKey);

        string cacheKey = BuildCacheKey(httpContext, idempotencyKey);
        string requestHash = await ComputeRequestBodyHashAsync(httpContext.Request, httpContext.RequestAborted);

        IIdempotencyStore? durableStore = httpContext.RequestServices.GetService<IIdempotencyStore>();
        if (durableStore is not null)
        {
            return await ExecuteWithDurableStoreAsync(
                durableStore,
                httpContext,
                context,
                next,
                cacheKey,
                requestHash);
        }

        ICacheService cacheService = httpContext.RequestServices.GetRequiredService<ICacheService>();
        return await ExecuteWithCacheFallbackAsync(
            cacheService,
            httpContext,
            context,
            next,
            cacheKey,
            requestHash);
    }

    private async ValueTask<object?> ExecuteWithDurableStoreAsync(
        IIdempotencyStore store,
        HttpContext httpContext,
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next,
        string key,
        string requestHash)
    {
        var acquireRequest = new IdempotencyRequest(key, requestHash, DefaultLeaseDuration);
        IdempotencyAcquireResult acquire = await store.TryAcquireAsync(acquireRequest, httpContext.RequestAborted);

        for (int attempt = 0;
             acquire.Status == IdempotencyAcquireStatus.InProgress && attempt < MaxInProgressPollAttempts;
             attempt++)
        {
            await Task.Delay(InProgressPollDelay, httpContext.RequestAborted);
            acquire = await store.TryAcquireAsync(acquireRequest, httpContext.RequestAborted);
        }

        switch (acquire.Status)
        {
            case IdempotencyAcquireStatus.PayloadMismatch:
                RecordOutcome("payload_mismatch");
                return BuildPayloadMismatchProblem();

            case IdempotencyAcquireStatus.Completed when acquire.Record is not null:
                RecordOutcome("replayed");
                return BuildDurableReplayResult(httpContext, acquire.Record);

            case IdempotencyAcquireStatus.InProgress:
                RecordOutcome("in_progress");
                httpContext.Response.Headers.RetryAfter = "1";
                return Microsoft.AspNetCore.Http.Results.Problem(
                    title: "Idempotency.InProgress",
                    detail: $"A request with '{IdempotencyKeyHeaderName}' is currently being processed. Retry shortly.",
                    statusCode: StatusCodes.Status409Conflict);

            default:
                RecordOutcome("acquired");
                break;
        }

        bool completed = false;
        try
        {
            object? result = await next(context);

            if (result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusCodeResult)
            {
                int statusCode = statusCodeResult.StatusCode.Value;
                object? value = result is IValueHttpResult valueResult ? valueResult.Value : null;
                string? responseJson = value is null ? null : JsonSerializer.Serialize(value);
                string? contentType = value is null ? null : "application/json";
                string? location = httpContext.Response.Headers.Location.FirstOrDefault();

                var record = new IdempotencyRecord(
                    statusCode,
                    responseJson,
                    contentType,
                    requestHash,
                    location);

                await store.CompleteAsync(
                    key,
                    record,
                    TimeSpan.FromMinutes(cacheDurationInMinutes),
                    CancellationToken.None);

                completed = true;
            }

            return result;
        }
        finally
        {
            if (!completed)
            {
                await store.ReleaseAsync(key, CancellationToken.None);
            }
        }
    }

    private async ValueTask<object?> ExecuteWithCacheFallbackAsync(
        ICacheService cacheService,
        HttpContext httpContext,
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next,
        string cacheKey,
        string requestHash)
    {
        IdempotentResponse? existingResponse = await cacheService.GetAsync<IdempotentResponse>(
            cacheKey,
            httpContext.RequestAborted);

        if (existingResponse is not null)
        {
            return BuildCacheReplayResult(httpContext, existingResponse, requestHash);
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
                return BuildCacheReplayResult(httpContext, cachedResponse, requestHash);
            }

            RecordOutcome("acquired");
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

    private static IResult BuildPayloadMismatchProblem()
    {
        return Microsoft.AspNetCore.Http.Results.Problem(
            title: "Idempotency.PayloadMismatch",
            detail: $"The '{IdempotencyKeyHeaderName}' header was already used with a different request payload.",
            statusCode: StatusCodes.Status409Conflict);
    }

    private static IResult BuildDurableReplayResult(
        HttpContext httpContext,
        IdempotencyRecord record)
    {
        httpContext.Response.Headers.TryAdd(IdempotentReplayedHeaderName, "true");

        if (!string.IsNullOrWhiteSpace(record.Location))
        {
            httpContext.Response.Headers.Location = record.Location;
        }

        return record.ResponseJson is null
            ? Microsoft.AspNetCore.Http.Results.StatusCode(record.StatusCode)
            : Microsoft.AspNetCore.Http.Results.Content(
                record.ResponseJson,
                record.ContentType ?? "application/json",
                statusCode: record.StatusCode);
    }

    private static IResult BuildCacheReplayResult(
        HttpContext httpContext,
        IdempotentResponse cachedResponse,
        string requestHash)
    {
        if (!string.IsNullOrEmpty(cachedResponse.RequestHash) &&
            !string.Equals(cachedResponse.RequestHash, requestHash, StringComparison.Ordinal))
        {
            RecordOutcome("payload_mismatch");
            return BuildPayloadMismatchProblem();
        }

        RecordOutcome("replayed");
        httpContext.Response.Headers.TryAdd(IdempotentReplayedHeaderName, "true");

        if (!string.IsNullOrWhiteSpace(cachedResponse.Location))
        {
            httpContext.Response.Headers.Location = cachedResponse.Location;
        }

        return cachedResponse.Value is null
            ? Microsoft.AspNetCore.Http.Results.StatusCode(cachedResponse.StatusCode)
            : Microsoft.AspNetCore.Http.Results.Json(cachedResponse.Value, statusCode: cachedResponse.StatusCode);
    }

    private static void RecordOutcome(string outcome)
    {
        IdempotencyOutcomes.Add(1, new TagList { { "outcome", outcome } });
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
