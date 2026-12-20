using Evently.Common.Application.Caching;
using Evently.Common.Infrastructure.Caching;
using Evently.Common.Presentation.Filters;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Evently.Common.UnitTests.Presentation;

public sealed class IdempotencyFilterTests
{
    private static (DefaultHttpContext Context, ICacheService CacheService) CreateContext(string? idempotencyKey = null)
    {
        var memoryCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        ICacheService cacheService = new CacheService(memoryCache);

        var services = new ServiceCollection();
        services.AddSingleton(cacheService);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Path = "/orders";

        if (idempotencyKey is not null)
        {
            httpContext.Request.Headers[IdempotencyFilter.IdempotencyKeyHeaderName] = idempotencyKey;
        }

        return (httpContext, cacheService);
    }

    [Fact]
    public async Task InvokeAsync_ShouldPassThrough_WhenKeyMissingAndOptional()
    {
        var filter = new IdempotencyFilter(required: false);
        (DefaultHttpContext httpContext, _) = CreateContext();
        var invocationContext = new DefaultEndpointFilterInvocationContext(httpContext);
        bool called = false;

        object? result = await filter.InvokeAsync(invocationContext, _ =>
        {
            called = true;
            return ValueTask.FromResult<object?>(Results.Ok("created"));
        });

        called.Should().BeTrue();
        result.Should().BeOfType<Ok<string>>();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturnBadRequest_WhenKeyMissingAndRequired()
    {
        var filter = new IdempotencyFilter(required: true);
        (DefaultHttpContext httpContext, _) = CreateContext();
        var invocationContext = new DefaultEndpointFilterInvocationContext(httpContext);

        object? result = await filter.InvokeAsync(invocationContext, _ => ValueTask.FromResult<object?>(Results.Ok()));

        ProblemHttpResult problem = result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturnBadRequest_WhenKeyIsNotValidGuid()
    {
        var filter = new IdempotencyFilter();
        (DefaultHttpContext httpContext, _) = CreateContext("not-a-guid");
        var invocationContext = new DefaultEndpointFilterInvocationContext(httpContext);

        object? result = await filter.InvokeAsync(invocationContext, _ => ValueTask.FromResult<object?>(Results.Ok()));

        ProblemHttpResult problem = result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_ShouldCacheAndReplayResponse_WhenSameKeySentTwice()
    {
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();
        (DefaultHttpContext firstContext, ICacheService sharedCache) = CreateContext(key);
        int handlerExecutions = 0;

        await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(firstContext),
            _ =>
            {
                handlerExecutions++;
                return ValueTask.FromResult<object?>(Results.Ok(new { OrderId = 42 }));
            });

        var secondServices = new ServiceCollection();
        secondServices.AddSingleton(sharedCache);
        var secondContext = new DefaultHttpContext { RequestServices = secondServices.BuildServiceProvider() };
        secondContext.Request.Method = HttpMethods.Post;
        secondContext.Request.Path = "/orders";
        secondContext.Request.Headers[IdempotencyFilter.IdempotencyKeyHeaderName] = key;

        object? replayed = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(secondContext),
            _ =>
            {
                handlerExecutions++;
                return ValueTask.FromResult<object?>(Results.Ok(new { OrderId = 99 }));
            });

        handlerExecutions.Should().Be(1);
        secondContext.Response.Headers[IdempotencyFilter.IdempotentReplayedHeaderName].ToString().Should().Be("true");
        replayed.Should().NotBeNull();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturnConflict_WhenSameKeyReusedWithDifferentPayload()
    {
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();
        (DefaultHttpContext firstContext, ICacheService sharedCache) = CreateContext(key);
        firstContext.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"amount\":10}"));

        await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(firstContext),
            _ => ValueTask.FromResult<object?>(Results.Ok("ok")));

        var secondServices = new ServiceCollection();
        secondServices.AddSingleton(sharedCache);
        var secondContext = new DefaultHttpContext { RequestServices = secondServices.BuildServiceProvider() };
        secondContext.Request.Method = HttpMethods.Post;
        secondContext.Request.Path = "/orders";
        secondContext.Request.Headers[IdempotencyFilter.IdempotencyKeyHeaderName] = key;
        secondContext.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"amount\":999}"));

        object? result = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(secondContext),
            _ => ValueTask.FromResult<object?>(Results.Ok("should-not-run")));

        ProblemHttpResult problem = result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task InvokeAsync_ShouldExecuteHandlerOnce_WhenConcurrentDuplicateRequestsArrive()
    {
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();
        (DefaultHttpContext firstContext, ICacheService sharedCache) = CreateContext(key);

        var secondServices = new ServiceCollection();
        secondServices.AddSingleton(sharedCache);
        var secondContext = new DefaultHttpContext { RequestServices = secondServices.BuildServiceProvider() };
        secondContext.Request.Method = HttpMethods.Post;
        secondContext.Request.Path = "/orders";
        secondContext.Request.Headers[IdempotencyFilter.IdempotencyKeyHeaderName] = key;

        int handlerExecutions = 0;

        Task<object?> firstCall = Task.Run(async () => await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(firstContext),
            async _ =>
            {
                Interlocked.Increment(ref handlerExecutions);
                await Task.Delay(50);
                return Results.Ok(new { OrderId = 1 });
            }));

        Task<object?> secondCall = Task.Run(async () => await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(secondContext),
            async _ =>
            {
                Interlocked.Increment(ref handlerExecutions);
                await Task.Delay(50);
                return Results.Ok(new { OrderId = 2 });
            }));

        await Task.WhenAll(firstCall, secondCall);

        handlerExecutions.Should().Be(1);
    }
}
