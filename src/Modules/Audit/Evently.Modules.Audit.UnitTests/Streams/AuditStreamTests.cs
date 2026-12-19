using Evently.Common.Domain;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Audit.UnitTests.Streams;

public class AuditStreamTests : BaseTest
{
    [Fact]
    public void Append_ShouldIncrementVersionsSequentially_WhenAppendingToNewStream()
    {
        // Arrange
        string entityId = Guid.NewGuid().ToString("D");
        string streamId = $"Order:{entityId}";
        AuditStream stream = AuditStream.Create(streamId).Value;
        DateTime firstOccurredOnUtc = DateTime.UtcNow.AddMinutes(-5);
        DateTime secondOccurredOnUtc = DateTime.UtcNow;

        // Act
        Result<StoredEvent> firstResult = stream.Append(
            Guid.NewGuid(),
            "OrderCreated",
            "Order",
            entityId,
            "Ticketing",
            "{\"totalPrice\":100}",
            null,
            "customer-1",
            firstOccurredOnUtc,
            firstOccurredOnUtc,
            ExpectedVersion.NoStream);

        Result<StoredEvent> secondResult = stream.Append(
            Guid.NewGuid(),
            "OrderPaid",
            "Order",
            entityId,
            "Ticketing",
            "{\"paid\":true}",
            null,
            "customer-1",
            secondOccurredOnUtc,
            secondOccurredOnUtc,
            expectedVersion: 1);

        // Assert
        firstResult.IsSuccess.Should().BeTrue();
        firstResult.Value.Version.Should().Be(1);

        secondResult.IsSuccess.Should().BeTrue();
        secondResult.Value.Version.Should().Be(2);

        stream.CurrentVersion.Should().Be(2);
        stream.Events.Should().HaveCount(2);
        stream.UncommittedEvents.Should().HaveCount(2);
        stream.EntityType.Should().Be("Order");
        stream.EntityId.Should().Be(entityId);
        stream.CreatedOnUtc.Should().Be(firstOccurredOnUtc);
        stream.LastUpdatedOnUtc.Should().Be(secondOccurredOnUtc);
    }

    [Fact]
    public void Append_ShouldReturnConcurrencyConflict_WhenExpectedVersionDoesNotMatchCurrentVersion()
    {
        // Arrange
        AuditStream stream = AuditStream.Create("User:42").Value;
        DateTime now = DateTime.UtcNow;

        stream.Append(
            Guid.NewGuid(),
            "UserRegistered",
            "User",
            "42",
            "Users",
            "{}",
            null,
            "42",
            now,
            now,
            ExpectedVersion.NoStream);

        // Act
        Result<StoredEvent> conflictResult = stream.Append(
            Guid.NewGuid(),
            "UserProfileUpdated",
            "User",
            "42",
            "Users",
            "{}",
            null,
            "42",
            now,
            now,
            expectedVersion: ExpectedVersion.NoStream);

        // Assert
        conflictResult.IsFailure.Should().BeTrue();
        conflictResult.Error.Type.Should().Be(ErrorType.Conflict);
        conflictResult.Error.Code.Should().Be("Audit.ConcurrencyConflict");
        stream.CurrentVersion.Should().Be(1);
    }

    [Fact]
    public void Append_ShouldReturnFailure_WhenExpectedVersionIsLessThanAny()
    {
        // Arrange
        AuditStream stream = AuditStream.Create("Event:99").Value;
        DateTime now = DateTime.UtcNow;

        // Act
        Result<StoredEvent> result = stream.Append(
            Guid.NewGuid(),
            "EventPublished",
            "Event",
            "99",
            "Events",
            "{}",
            null,
            null,
            now,
            now,
            expectedVersion: -2);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Audit.InvalidExpectedVersion");
    }

    [Fact]
    public void Append_ShouldReturnConflict_WhenEventIdAlreadyExistsInStream()
    {
        // Arrange
        var duplicateEventId = Guid.NewGuid();
        AuditStream stream = AuditStream.Create("Ticket:7").Value;
        DateTime now = DateTime.UtcNow;

        stream.Append(
            duplicateEventId,
            "TicketIssued",
            "Ticket",
            "7",
            "Ticketing",
            "{}",
            null,
            null,
            now,
            now,
            ExpectedVersion.Any);

        // Act
        Result<StoredEvent> duplicateResult = stream.Append(
            duplicateEventId,
            "TicketIssued",
            "Ticket",
            "7",
            "Ticketing",
            "{}",
            null,
            null,
            now,
            now,
            ExpectedVersion.Any);

        // Assert
        duplicateResult.IsFailure.Should().BeTrue();
        duplicateResult.Error.Should().Be(AuditErrors.EventAlreadyExists(duplicateEventId));
    }

    [Fact]
    public void Rehydrate_ShouldRestoreVersionAndClearUncommittedEvents()
    {
        // Arrange
        DateTime t1 = DateTime.UtcNow.AddMinutes(-10);
        DateTime t2 = DateTime.UtcNow.AddMinutes(-5);

        StoredEvent event2 = StoredEvent.Create(
            Guid.NewGuid(), "Event:10", 2, "EventRescheduled", "Event", "10", "Events", "{}", null, null, t2, t2).Value;
        StoredEvent event1 = StoredEvent.Create(
            Guid.NewGuid(), "Event:10", 1, "EventPublished", "Event", "10", "Events", "{}", null, null, t1, t1).Value;

        // Act
        Result<AuditStream> rehydratedResult = AuditStream.Rehydrate("Event:10", [event2, event1]);

        // Assert
        rehydratedResult.IsSuccess.Should().BeTrue();
        AuditStream stream = rehydratedResult.Value;
        stream.CurrentVersion.Should().Be(2);
        stream.Events.Select(e => e.Version).Should().ContainInOrder(1, 2);
        stream.UncommittedEvents.Should().BeEmpty();
        stream.CreatedOnUtc.Should().Be(t1);
        stream.LastUpdatedOnUtc.Should().Be(t2);

        Result<StoredEvent> nextResult = stream.Append(
            Guid.NewGuid(), "EventCanceled", "Event", "10", "Events", "{}", null, null, DateTime.UtcNow, DateTime.UtcNow, expectedVersion: 2);

        nextResult.IsSuccess.Should().BeTrue();
        nextResult.Value.Version.Should().Be(3);

        stream.MarkEventsAsCommitted();
        stream.UncommittedEvents.Should().BeEmpty();
    }
}
