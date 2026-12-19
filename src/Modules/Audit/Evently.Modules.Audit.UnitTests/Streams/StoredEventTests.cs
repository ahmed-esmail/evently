using Evently.Common.Domain;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Audit.UnitTests.Streams;

public class StoredEventTests : BaseTest
{
    [Fact]
    public void Create_ShouldReturnStoredEventAndRaiseDomainEvent_WhenInputsAreValid()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        string streamId = $"Event:{Guid.NewGuid():D}";
        string entityId = Guid.NewGuid().ToString("D");
        DateTime occurredOnUtc = DateTime.UtcNow.AddMinutes(-1);
        DateTime recordedOnUtc = DateTime.UtcNow;

        // Act
        Result<StoredEvent> result = StoredEvent.Create(
            eventId,
            streamId,
            version: 1,
            eventType: "EventPublished",
            entityType: "Event",
            entityId: entityId,
            sourceModule: "Events",
            payload: "{\"title\":\"DotNet Conf\"}",
            metadata: "{\"correlationId\":\"abc\"}",
            actorId: "user-123",
            occurredOnUtc: occurredOnUtc,
            recordedOnUtc: recordedOnUtc);

        // Assert
        result.IsSuccess.Should().BeTrue();
        StoredEvent storedEvent = result.Value;
        storedEvent.Id.Should().Be(eventId);
        storedEvent.StreamId.Should().Be(streamId);
        storedEvent.Version.Should().Be(1);
        storedEvent.EventType.Should().Be("EventPublished");
        storedEvent.EntityType.Should().Be("Event");
        storedEvent.EntityId.Should().Be(entityId);
        storedEvent.SourceModule.Should().Be("Events");
        storedEvent.ActorId.Should().Be("user-123");

        AuditEventAppendedDomainEvent domainEvent =
            AssertDomainEventWasPublished<AuditEventAppendedDomainEvent>(storedEvent);

        domainEvent.StoredEventId.Should().Be(eventId);
        domainEvent.StreamId.Should().Be(streamId);
        domainEvent.Version.Should().Be(1);
        domainEvent.EventType.Should().Be("EventPublished");
    }

    [Fact]
    public void Create_ShouldReturnFailure_WhenStreamIdIsEmpty()
    {
        // Act
        Result<StoredEvent> result = StoredEvent.Create(
            Guid.NewGuid(),
            streamId: "   ",
            version: 1,
            eventType: "EventPublished",
            entityType: "Event",
            entityId: "1",
            sourceModule: "Events",
            payload: "{}",
            metadata: null,
            actorId: null,
            occurredOnUtc: DateTime.UtcNow,
            recordedOnUtc: DateTime.UtcNow);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AuditErrors.InvalidStreamId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_ShouldReturnFailure_WhenVersionIsNotPositive(long version)
    {
        // Act
        Result<StoredEvent> result = StoredEvent.Create(
            Guid.NewGuid(),
            streamId: "Event:1",
            version: version,
            eventType: "EventPublished",
            entityType: "Event",
            entityId: "1",
            sourceModule: "Events",
            payload: "{}",
            metadata: null,
            actorId: null,
            occurredOnUtc: DateTime.UtcNow,
            recordedOnUtc: DateTime.UtcNow);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AuditErrors.InvalidVersion);
    }

    [Fact]
    public void Create_ShouldReturnFailure_WhenPayloadIsEmpty()
    {
        // Act
        Result<StoredEvent> result = StoredEvent.Create(
            Guid.NewGuid(),
            streamId: "Event:1",
            version: 1,
            eventType: "EventPublished",
            entityType: "Event",
            entityId: "1",
            sourceModule: "Events",
            payload: "",
            metadata: null,
            actorId: null,
            occurredOnUtc: DateTime.UtcNow,
            recordedOnUtc: DateTime.UtcNow);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AuditErrors.InvalidPayload);
    }
}
