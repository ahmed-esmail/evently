using System.Text.Json;
using Evently.Api.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Evently.Api.UnitTests.Middleware;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_ShouldReturnInternalServerErrorProblemDetailsWithCorrelationId()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);

        using var responseStream = new MemoryStream();
        var context = new DefaultHttpContext
        {
            TraceIdentifier = "corr-9876"
        };
        context.Response.Body = responseStream;

        bool handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("Boom"),
            CancellationToken.None);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.ContentType.Should().StartWith("application/problem+json");

        responseStream.Position = 0;
        ProblemDetails? problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(responseStream);

        problem.Should().NotBeNull();
        problem.Status.Should().Be(StatusCodes.Status500InternalServerError);
        problem.Type.Should().Be("https://datatracker.ietf.org/doc/html/rfc9110#section-15.6.1");
        problem.Title.Should().Be("Server failure");
        problem.Extensions.Should().ContainKey("correlationId");
        problem.Extensions["correlationId"]?.ToString().Should().Be("corr-9876");
    }
}
