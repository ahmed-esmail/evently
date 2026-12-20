using Evently.Common.Infrastructure.Outbox;
using FluentAssertions;

namespace Evently.Common.UnitTests.Infrastructure;

public sealed class MessageRetryPolicyTests
{
    [Fact]
    public void Evaluate_ShouldMarkProcessedWithNullError_WhenSucceeded()
    {
        DateTime now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        MessageRetryPolicy.RetryOutcome outcome = MessageRetryPolicy.Evaluate(
            previousError: "[attempt 1/3] transient failure",
            exception: null,
            utcNow: now);

        outcome.ProcessedOnUtc.Should().Be(now);
        outcome.Error.Should().BeNull();
        outcome.IsDeadLettered.Should().BeFalse();
    }

    [Fact]
    public void Evaluate_ShouldScheduleRetry_BeforeMaxAttemptsReached()
    {
        DateTime now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        MessageRetryPolicy.RetryOutcome first = MessageRetryPolicy.Evaluate(
            previousError: null,
            exception: new InvalidOperationException("transient-1"),
            utcNow: now);

        first.ProcessedOnUtc.Should().BeNull();
        first.AttemptCount.Should().Be(1);
        first.IsDeadLettered.Should().BeFalse();
        first.Error.Should().StartWith("[attempt 1/3]");

        MessageRetryPolicy.RetryOutcome second = MessageRetryPolicy.Evaluate(
            previousError: first.Error,
            exception: new InvalidOperationException("transient-2"),
            utcNow: now);

        second.ProcessedOnUtc.Should().BeNull();
        second.AttemptCount.Should().Be(2);
        second.IsDeadLettered.Should().BeFalse();
        second.Error.Should().StartWith("[attempt 2/3]");
    }

    [Fact]
    public void Evaluate_ShouldDeadLetter_WhenMaxAttemptsExhausted()
    {
        DateTime now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        MessageRetryPolicy.RetryOutcome outcome = MessageRetryPolicy.Evaluate(
            previousError: "[attempt 2/3] System.InvalidOperationException: transient",
            exception: new InvalidOperationException("permanent"),
            utcNow: now);

        outcome.ProcessedOnUtc.Should().Be(now);
        outcome.AttemptCount.Should().Be(3);
        outcome.IsDeadLettered.Should().BeTrue();
        outcome.Error.Should().StartWith("[dead-lettered after 3 attempts]");
    }
}
