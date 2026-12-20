using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Primitives;
using Serilog.Context;

namespace Evently.Api.Middleware;

internal sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    internal const string CorrelationIdHeaderName = "X-Correlation-Id";
    internal const string TraceIdHeaderName = "X-Trace-Id";

    public async Task InvokeAsync(HttpContext context)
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
            await next(context);
        }
    }

    private static string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(CorrelationIdHeaderName, out StringValues headerValue) &&
            !StringValues.IsNullOrEmpty(headerValue))
        {
            string candidate = headerValue.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(candidate) && ValidCorrelationIdRegex().IsMatch(candidate))
            {
                return candidate;
            }
        }

        return Guid.NewGuid().ToString("D");
    }

    [GeneratedRegex("^[a-zA-Z0-9._:-]{1,128}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ValidCorrelationIdRegex();
}
