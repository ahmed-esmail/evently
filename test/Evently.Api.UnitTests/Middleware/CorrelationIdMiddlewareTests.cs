using Evently.Api.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Evently.Api.UnitTests.Middleware;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_ShouldPreserveIncomingCorrelationIdHeader()
    {
        const string incomingId = "req-abc-12345";
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers[CorrelationIdMiddleware.CorrelationIdHeaderName] = incomingId;

        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await responseFeature.FireOnStartingAsync();

        context.TraceIdentifier.Should().Be(incomingId);
        context.Response.Headers[CorrelationIdMiddleware.CorrelationIdHeaderName].ToString().Should().Be(incomingId);
    }

    [Fact]
    public async Task InvokeAsync_ShouldGenerateCorrelationId_WhenHeaderMissing()
    {
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);

        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await responseFeature.FireOnStartingAsync();

        Guid.TryParse(context.TraceIdentifier, out Guid parsed).Should().BeTrue();
        parsed.Should().NotBeEmpty();
        context.Response.Headers[CorrelationIdMiddleware.CorrelationIdHeaderName].ToString()
            .Should().Be(context.TraceIdentifier);
    }

    [Fact]
    public async Task InvokeAsync_ShouldGenerateFreshCorrelationId_WhenIncomingHeaderTooLong()
    {
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers[CorrelationIdMiddleware.CorrelationIdHeaderName] = new string('x', 200);

        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await responseFeature.FireOnStartingAsync();

        Guid.TryParse(context.TraceIdentifier, out _).Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ShouldRejectControlCharactersInIncomingCorrelationId()
    {
        var responseFeature = new TestHttpResponseFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        context.Request.Headers[CorrelationIdMiddleware.CorrelationIdHeaderName] = "bad\r\nforged-log-line";

        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await responseFeature.FireOnStartingAsync();

        Guid.TryParse(context.TraceIdentifier, out _).Should().BeTrue();
    }
}
