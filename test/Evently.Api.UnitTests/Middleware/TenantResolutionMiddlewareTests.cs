using System.Security.Claims;
using System.Text.Json;
using Evently.Api.Middleware;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Domain.MultiTenancy;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Evently.Api.UnitTests.Middleware;

public sealed class TenantResolutionMiddlewareTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class CapturingLogSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Fact]
    public async Task InvokeAsync_ShouldPassThroughWithoutSettingTenant_WhenDisabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        string? observedTenant = "sentinel";
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers["X-Tenant-Id"] = "tenant-alpha";

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                observedTenant = tenantContext.TenantId;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions { Enabled = false, RequireTenant = true }));

        await middleware.InvokeAsync(context, tenantContext);
        await responseFeature.FireOnStartingAsync();

        observedTenant.Should().BeNull();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.Headers.Should().NotContainKey("X-Tenant-Id");
    }

    [Fact]
    public async Task InvokeAsync_ShouldPrioritizeJwtClaimOverHeaderSubdomainAndDefault()
    {
        var tenantContext = new AsyncLocalTenantContext();
        string? observedTenant = null;
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "claim-tenant")], "Bearer"))
        };
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers["X-Tenant-Id"] = "header-tenant";
        context.Request.Host = new HostString("subdomain-tenant.evently.com");

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                observedTenant = tenantContext.TenantId;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                EnableSubdomainResolution = true,
                DefaultTenantId = "default-tenant"
            }));

        await middleware.InvokeAsync(context, tenantContext);
        await responseFeature.FireOnStartingAsync();

        observedTenant.Should().Be("claim-tenant");
        tenantContext.TenantId.Should().BeNull();
        context.Response.Headers["X-Tenant-Id"].ToString().Should().Be("claim-tenant");
    }

    [Fact]
    public async Task InvokeAsync_ShouldResolveFromHeaderOverSubdomainAndDefault()
    {
        var tenantContext = new AsyncLocalTenantContext();
        string? observedTenant = null;
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers["X-Tenant-Id"] = "  header-tenant  ";
        context.Request.Host = new HostString("subdomain-tenant.evently.com");

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                observedTenant = tenantContext.TenantId;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                EnableSubdomainResolution = true,
                DefaultTenantId = "default-tenant"
            }));

        await middleware.InvokeAsync(context, tenantContext);
        await responseFeature.FireOnStartingAsync();

        observedTenant.Should().Be("header-tenant");
        context.Response.Headers["X-Tenant-Id"].ToString().Should().Be("header-tenant");
    }

    [Theory]
    [InlineData("acme.evently.com", "acme")]
    [InlineData("acme.api.evently.com", "acme")]
    [InlineData("acme.localhost", "acme")]
    public async Task InvokeAsync_ShouldResolveFromSubdomain_WhenEnabled(string host, string expectedTenant)
    {
        var tenantContext = new AsyncLocalTenantContext();
        string? observedTenant = null;
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                observedTenant = tenantContext.TenantId;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                EnableSubdomainResolution = true
            }));

        await middleware.InvokeAsync(context, tenantContext);

        observedTenant.Should().Be(expectedTenant);
    }

    [Theory]
    [InlineData("www.evently.com")]
    [InlineData("evently.com")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public void ExtractSubdomain_ShouldReturnNull_ForApexWwwLocalhostOrIp(string host)
    {
        TenantResolutionMiddleware.ExtractSubdomain(host).Should().BeNull();
    }

    [Fact]
    public async Task InvokeAsync_ShouldFallbackToDefaultTenant_WhenNoSourceMatches()
    {
        var tenantContext = new AsyncLocalTenantContext();
        string? observedTenant = null;
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("evently.com");

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                observedTenant = tenantContext.TenantId;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                EnableSubdomainResolution = false,
                DefaultTenantId = "default-tenant"
            }));

        await middleware.InvokeAsync(context, tenantContext);

        observedTenant.Should().Be("default-tenant");
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400ProblemDetails_WhenRequireTenantAndUnresolved()
    {
        var tenantContext = new AsyncLocalTenantContext();
        bool nextInvoked = false;
        using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext
        {
            TraceIdentifier = "corr-123"
        };
        context.Request.Path = "/events";
        context.Response.Body = responseBody;

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextInvoked = true;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                RequireTenant = true
            }));

        await middleware.InvokeAsync(context, tenantContext);

        nextInvoked.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        responseBody.Position = 0;
        ProblemDetails? problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(responseBody, JsonOptions);
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(StatusCodes.Status400BadRequest);
        problem.Title.Should().Be(TenantErrors.Missing.Code);
        problem.Detail.Should().Be(TenantErrors.Missing.Description);
        problem.Extensions.Should().ContainKey("correlationId");
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    [InlineData("/swagger/index.html")]
    [InlineData("/scalar/v1")]
    [InlineData("/openapi/v1.json")]
    public async Task InvokeAsync_ShouldSkipRequireTenantCheck_ForExcludedPaths(string path)
    {
        var tenantContext = new AsyncLocalTenantContext();
        bool nextInvoked = false;
        var context = new DefaultHttpContext();
        context.Request.Path = path;

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextInvoked = true;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions
            {
                Enabled = true,
                RequireTenant = true
            }));

        await middleware.InvokeAsync(context, tenantContext);

        nextInvoked.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400ProblemDetails_WhenTenantFormatIsInvalid()
    {
        var tenantContext = new AsyncLocalTenantContext();
        bool nextInvoked = false;
        using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Path = "/events";
        context.Request.Headers["X-Tenant-Id"] = "invalid tenant; DROP TABLE events;";
        context.Response.Body = responseBody;

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextInvoked = true;
                return Task.CompletedTask;
            },
            Options.Create(new TenantOptions { Enabled = true }));

        await middleware.InvokeAsync(context, tenantContext);

        nextInvoked.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        responseBody.Position = 0;
        ProblemDetails? problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(responseBody, JsonOptions);
        problem.Should().NotBeNull();
        problem!.Title.Should().Be(TenantErrors.InvalidFormat.Code);
    }

    [Fact]
    public async Task InvokeAsync_ShouldEnrichSerilogLogContextAndRestoreContextOnException()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var sink = new CapturingLogSink();
        using Logger logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(sink)
            .CreateLogger();

        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = "tenant-observability";

        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                logger.Information("Processing request");
                throw new InvalidOperationException("Boom");
            },
            Options.Create(new TenantOptions { Enabled = true }));

        Func<Task> act = () => middleware.InvokeAsync(context, tenantContext);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Boom");

        tenantContext.TenantId.Should().BeNull();
        tenantContext.HasTenant.Should().BeFalse();

        sink.Events.Should().ContainSingle();
        sink.Events[0].Properties.Should().ContainKey(TenantResolutionMiddleware.LogContextPropertyName);
        sink.Events[0].Properties[TenantResolutionMiddleware.LogContextPropertyName]
            .ToString()
            .Should().Be("\"tenant-observability\"");
    }
}
