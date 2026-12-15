using System.Diagnostics;
using Microsoft.Extensions.Primitives;
using Serilog.Context;

namespace Evently.Api.Middleware;

internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    internal const string CorrelationIdHeaderName = "X-Correlation-Id";
    internal const string TraceIdHeaderName = "X-Trace-Id";

    public Task InvokeAsync(HttpContext context)
    {
        string correlationId = ResolveCorrelationId(context);

        context.TraceIdentifier = correlationId;
        Activity.Current?.SetTag("correlation.id", correlationId);

        context.Response.OnStarting(() =>
        {
            context.Response.Headers.TryAdd(CorrelationIdHeaderName, correlationId);

            string? traceId = Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrWhiteSpace(traceId))
            {
                context.Response.Headers.TryAdd(TraceIdHeaderName, traceId);
            }

            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            return next(context);
        }
    }

    private static string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(CorrelationIdHeaderName, out StringValues headerValue) &&
            !StringValues.IsNullOrEmpty(headerValue))
        {
            string candidate = headerValue.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(candidate) && candidate.Length <= 128)
            {
                return candidate;
            }
        }

        return Guid.NewGuid().ToString("D");
    }
}
