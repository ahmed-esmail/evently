using System.Collections.Concurrent;
using System.Text;
using Evently.Common.Application.Idempotency;
using Evently.Common.Infrastructure.Idempotency;
using Evently.Common.Presentation.Filters;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Common.UnitTests.Presentation;

public sealed class DurableIdempotencyFilterTests
{
    [Fact]
    public async Task InvokeAsync_ShouldAcquireCompleteAndReplayViaDurableStore()
    {
        var store = new InMemoryDurableIdempotencyStore();
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();

        DefaultHttpContext firstContext = CreateContext(store, key, "{\"qty\":1}");
        int executions = 0;

        object? firstResult = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(firstContext),
            _ =>
            {
                executions++;
                return ValueTask.FromResult<object?>(Results.Ok(new { OrderId = 101 }));
            });

        firstResult.Should().NotBeNull();
        executions.Should().Be(1);

        IIdempotencyContext idempotencyContext = firstContext.RequestServices.GetRequiredService<IIdempotencyContext>();
        idempotencyContext.IdempotencyKey.Should().Be(Guid.Parse(key));

        DefaultHttpContext secondContext = CreateContext(store, key, "{\"qty\":1}");
        object? secondResult = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(secondContext),
            _ =>
            {
                executions++;
                return ValueTask.FromResult<object?>(Results.Ok(new { OrderId = 999 }));
            });

        executions.Should().Be(1);
        secondContext.Response.Headers[IdempotencyFilter.IdempotentReplayedHeaderName].ToString().Should().Be("true");
        ContentHttpResult replayed = secondResult.Should().BeOfType<ContentHttpResult>().Subject;
        replayed.StatusCode.Should().Be(StatusCodes.Status200OK);
        replayed.ResponseContent.Should().Contain("101");
    }

    [Fact]
    public async Task InvokeAsync_ShouldReleaseDurableKey_WhenHandlerReturnsFailureOrThrows()
    {
        var store = new InMemoryDurableIdempotencyStore();
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();

        DefaultHttpContext failingContext = CreateContext(store, key, "{}");
        await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(failingContext),
            _ => ValueTask.FromResult<object?>(Results.Problem(statusCode: StatusCodes.Status400BadRequest)));

        int retryExecutions = 0;
        DefaultHttpContext retryContext = CreateContext(store, key, "{}");
        await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(retryContext),
            _ =>
            {
                retryExecutions++;
                return ValueTask.FromResult<object?>(Results.Ok("recovered"));
            });

        retryExecutions.Should().Be(1);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturnConflictWithRetryAfter_WhenRequestStaysInProgress()
    {
        var store = new AlwaysInProgressIdempotencyStore();
        var filter = new IdempotencyFilter();
        DefaultHttpContext context = CreateContext(store, Guid.NewGuid().ToString(), "{}");

        object? result = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(context),
            _ => ValueTask.FromResult<object?>(Results.Ok()));

        ProblemHttpResult problem = result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        context.Response.Headers.RetryAfter.ToString().Should().Be("1");
    }

    [Fact]
    public async Task InvokeAsync_ShouldCoalesceConcurrentDuplicatesAcrossReplicas()
    {
        var store = new InMemoryDurableIdempotencyStore();
        var filter = new IdempotencyFilter();
        string key = Guid.NewGuid().ToString();
        int executions = 0;
        var leaderEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLeader = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<object?> first = Task.Run(async () =>
        {
            DefaultHttpContext ctx = CreateContext(store, key, "{\"item\":1}");
            return await filter.InvokeAsync(
                new DefaultEndpointFilterInvocationContext(ctx),
                async _ =>
                {
                    Interlocked.Increment(ref executions);
                    leaderEntered.SetResult();
                    await releaseLeader.Task;
                    return Results.Ok(new { Created = true });
                });
        });

        await leaderEntered.Task;

        Task<object?> second = Task.Run(async () =>
        {
            DefaultHttpContext ctx = CreateContext(store, key, "{\"item\":1}");
            return await filter.InvokeAsync(
                new DefaultEndpointFilterInvocationContext(ctx),
                _ =>
                {
                    Interlocked.Increment(ref executions);
                    return ValueTask.FromResult<object?>(Results.Ok(new { Created = false }));
                });
        });

        await Task.Delay(30);
        releaseLeader.SetResult();

        object?[] results = await Task.WhenAll(first, second);

        executions.Should().Be(1);
        results[1].Should().BeOfType<ContentHttpResult>();
    }

    private static DefaultHttpContext CreateContext(IIdempotencyStore store, string key, string body)
    {
        var services = new ServiceCollection();
        services.AddSingleton(store);
        services.AddScoped<IIdempotencyContext, IdempotencyContext>();

        var context = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/orders";
        context.Request.Headers[IdempotencyFilter.IdempotencyKeyHeaderName] = key;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return context;
    }

    private sealed class InMemoryDurableIdempotencyStore : IIdempotencyStore
    {
        private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

        public Task<IdempotencyAcquireResult> TryAcquireAsync(
            IdempotencyRequest request,
            CancellationToken cancellationToken = default)
        {
            var pending = new Entry(request.RequestHash, IsCompleted: false, Record: null);
            if (_entries.TryAdd(request.Key, pending))
            {
                return Task.FromResult(IdempotencyAcquireResult.Acquired());
            }

            Entry existing = _entries[request.Key];
            if (!string.Equals(existing.RequestHash, request.RequestHash, StringComparison.Ordinal))
            {
                return Task.FromResult(IdempotencyAcquireResult.PayloadMismatch());
            }

            return Task.FromResult(existing.IsCompleted && existing.Record is not null
                ? IdempotencyAcquireResult.Completed(existing.Record)
                : IdempotencyAcquireResult.InProgress());
        }

        public Task CompleteAsync(
            string key,
            IdempotencyRecord record,
            TimeSpan expiration,
            CancellationToken cancellationToken = default)
        {
            _entries[key] = new Entry(record.RequestHash, IsCompleted: true, Record: record);
            return Task.CompletedTask;
        }

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            if (_entries.TryGetValue(key, out Entry? entry) && !entry.IsCompleted)
            {
                _entries.TryRemove(key, out _);
            }

            return Task.CompletedTask;
        }

        private sealed record Entry(string RequestHash, bool IsCompleted, IdempotencyRecord? Record);
    }

    private sealed class AlwaysInProgressIdempotencyStore : IIdempotencyStore
    {
        public Task<IdempotencyAcquireResult> TryAcquireAsync(
            IdempotencyRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(IdempotencyAcquireResult.InProgress());

        public Task CompleteAsync(
            string key,
            IdempotencyRecord record,
            TimeSpan expiration,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
