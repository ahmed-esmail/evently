using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Domain;
using Evently.Common.Domain.MultiTenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Serilog.Context;

namespace Evently.Api.Middleware;

internal sealed partial class TenantResolutionMiddleware(
    RequestDelegate next,
    IOptions<TenantOptions> options)
{
    internal const string DefaultTenantHeaderName = "X-Tenant-Id";
    internal const string LogContextPropertyName = "TenantId";

    public async Task InvokeAsync(HttpContext context, ITenantContextSetter tenantContextSetter)
    {
        TenantOptions tenantOptions = options.Value;

        if (!tenantOptions.Enabled)
        {
            await next(context);
            return;
        }

        string? rawCandidate = ResolveRawTenantCandidate(context, tenantOptions);

        if (rawCandidate is not null)
        {
            string normalizedCandidate = rawCandidate.Trim();

            if (!IsValidTenantId(normalizedCandidate))
            {
                await WriteProblemDetailsAsync(context, TenantErrors.InvalidFormat);
                return;
            }

            await ExecuteWithTenantAsync(context, tenantContextSetter, tenantOptions, normalizedCandidate);
            return;
        }

        if (tenantOptions.RequireTenant && !IsExcludedPath(context.Request.Path, tenantOptions.ExcludedPaths))
        {
            await WriteProblemDetailsAsync(context, TenantErrors.Missing);
            return;
        }

        await ExecuteWithTenantAsync(context, tenantContextSetter, tenantOptions, null);
    }

    internal static string? ExtractSubdomain(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || IPAddress.TryParse(host, out _))
        {
            return null;
        }

        string[] parts = host.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        string? candidate = parts.Length switch
        {
            2 when string.Equals(parts[1], "localhost", StringComparison.OrdinalIgnoreCase) => parts[0],
            >= 3 => parts[0],
            _ => null
        };

        if (string.IsNullOrWhiteSpace(candidate) ||
            string.Equals(candidate, "www", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return candidate;
    }

    private static string? ResolveRawTenantCandidate(HttpContext context, TenantOptions tenantOptions)
    {
        if (!string.IsNullOrWhiteSpace(tenantOptions.ClaimType))
        {
            string? claimValue = context.User.FindFirst(tenantOptions.ClaimType)?.Value;
            if (!string.IsNullOrWhiteSpace(claimValue))
            {
                return claimValue;
            }
        }

        if (!string.IsNullOrWhiteSpace(tenantOptions.HeaderName) &&
            context.Request.Headers.TryGetValue(tenantOptions.HeaderName, out StringValues headerValue) &&
            !StringValues.IsNullOrEmpty(headerValue))
        {
            string headerCandidate = headerValue.ToString();
            if (!string.IsNullOrWhiteSpace(headerCandidate))
            {
                return headerCandidate;
            }
        }

        if (tenantOptions.EnableSubdomainResolution)
        {
            string? subdomain = ExtractSubdomain(context.Request.Host.Host);
            if (!string.IsNullOrWhiteSpace(subdomain))
            {
                return subdomain;
            }
        }

        if (!string.IsNullOrWhiteSpace(tenantOptions.DefaultTenantId))
        {
            return tenantOptions.DefaultTenantId;
        }

        return null;
    }

    private async Task ExecuteWithTenantAsync(
        HttpContext context,
        ITenantContextSetter tenantContextSetter,
        TenantOptions tenantOptions,
        string? tenantId)
    {
        if (tenantId is not null)
        {
            Activity.Current?.SetTag("tenant.id", tenantId);

            string headerName = string.IsNullOrWhiteSpace(tenantOptions.HeaderName)
                ? DefaultTenantHeaderName
                : tenantOptions.HeaderName;

            context.Response.OnStarting(() =>
            {
                context.Response.Headers.TryAdd(headerName, tenantId);
                return Task.CompletedTask;
            });
        }

        using IDisposable tenantScope = tenantContextSetter.SetTenant(tenantId);
        using IDisposable? logScope = tenantId is not null
            ? LogContext.PushProperty(LogContextPropertyName, tenantId)
            : null;

        await next(context);
    }

    private static bool IsExcludedPath(PathString requestPath, string[]? excludedPaths)
    {
        if (excludedPaths is null || excludedPaths.Length == 0)
        {
            return false;
        }

        foreach (string excludedPath in excludedPaths)
        {
            if (string.IsNullOrWhiteSpace(excludedPath))
            {
                continue;
            }

            string normalizedPath = excludedPath.StartsWith('/')
                ? excludedPath
                : $"/{excludedPath}";

            if (requestPath.StartsWithSegments(normalizedPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidTenantId(string tenantId) =>
        ValidTenantIdRegex().IsMatch(tenantId);

    private static async Task WriteProblemDetailsAsync(HttpContext context, Error error)
    {
        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.1",
            Title = error.Code,
            Detail = error.Description,
            Instance = context.Request.Path
        };

        problemDetails.Extensions["correlationId"] = context.TraceIdentifier;

        string? traceId = Activity.Current?.TraceId.ToString();
        if (!string.IsNullOrWhiteSpace(traceId))
        {
            problemDetails.Extensions["traceId"] = traceId;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ValidTenantIdRegex();
}
