using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Audit.UnitTests.Projections;

public class ProjectionTests : BaseTest
{
    [Fact]
    public void AuditEntry_FromStoredEvent_ShouldBuildFormattedSummary()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        DateTime now = DateTime.UtcNow;
        StoredEvent storedEvent = StoredEvent.Create(
            eventId,
            "User:abc",
            version: 3,
            eventType: "UserProfileUpdated",
            entityType: "User",
            entityId: "abc",
            sourceModule: "Users",
            payload: "{\"firstName\":\"Ada\"}",
            metadata: null,
            actorId: "abc",
            occurredOnUtc: now,
            recordedOnUtc: now).Value;

        // Act
        var entry = AuditEntry.FromStoredEvent(storedEvent);

        // Assert
        entry.Id.Should().Be(eventId);
        entry.StreamId.Should().Be("User:abc");
        entry.Version.Should().Be(3);
        entry.Summary.Should().Be("[Users] UserProfileUpdated on User:abc (v3)");
        entry.Payload.Should().Be("{\"firstName\":\"Ada\"}");
    }

    [Fact]
    public void EntityTimeline_ApplyEvent_ShouldUpdateLatestVersionAndPreserveEarliestTimestamp()
    {
        // Arrange
        DateTime t1 = DateTime.UtcNow.AddMinutes(-20);
        DateTime t2 = DateTime.UtcNow.AddMinutes(-10);
        DateTime t3 = DateTime.UtcNow;

        var timeline = EntityTimeline.Create(
            entityType: "Event",
            entityId: "evt-1",
            streamId: "Event:evt-1",
            version: 1,
            eventType: "EventPublished",
            sourceModule: "Events",
            actorId: "admin-1",
            occurredOnUtc: t2);

        // Act
        timeline.ApplyEvent(2, "EventRescheduled", "Events", "admin-2", t3);
        timeline.ApplyEvent(1, "BackfilledEvent", "Events", "system", t1);

        // Assert
        timeline.EventCount.Should().Be(3);
        timeline.LatestVersion.Should().Be(2);
        timeline.LastEventType.Should().Be("EventRescheduled");
        timeline.LastActorId.Should().Be("admin-2");
        timeline.FirstEventOnUtc.Should().Be(t1);
        timeline.LastEventOnUtc.Should().Be(t3);
    }
}
