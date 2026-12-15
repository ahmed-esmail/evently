using Evently.Common.Application.Caching;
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
        string cacheKey = $"idempotency:{httpContext.Request.Method}:{httpContext.Request.Path}:{idempotencyKey:N}";

        IdempotentResponse? cachedResponse = await cacheService.GetAsync<IdempotentResponse>(
            cacheKey,
            httpContext.RequestAborted);

        if (cachedResponse is not null)
        {
            httpContext.Response.Headers.TryAdd(IdempotentReplayedHeaderName, "true");

            return cachedResponse.Value is null
                ? Microsoft.AspNetCore.Http.Results.StatusCode(cachedResponse.StatusCode)
                : Microsoft.AspNetCore.Http.Results.Json(cachedResponse.Value, statusCode: cachedResponse.StatusCode);
        }

        object? result = await next(context);

        if (result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusCodeResult)
        {
            int statusCode = statusCodeResult.StatusCode.Value;
            object? value = result is IValueHttpResult valueResult ? valueResult.Value : null;

            await cacheService.SetAsync(
                cacheKey,
                new IdempotentResponse(statusCode, value),
                TimeSpan.FromMinutes(cacheDurationInMinutes),
                httpContext.RequestAborted);
        }

        return result;
    }

    public sealed record IdempotentResponse(int StatusCode, object? Value);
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
