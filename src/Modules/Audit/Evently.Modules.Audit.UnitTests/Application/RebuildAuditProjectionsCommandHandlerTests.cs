using Evently.Common.Application.Clock;
using Evently.Common.Domain;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Application.Projections.RebuildAuditProjections;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Audit.UnitTests.Application;

public class RebuildAuditProjectionsCommandHandlerTests : BaseTest
{
    [Fact]
    public async Task Handle_ShouldClearAndReplayAllEventsIntoProjections()
    {
        // Arrange
        IAuditEventStore eventStore = Substitute.For<IAuditEventStore>();
        IAuditProjectionRepository projectionRepository = Substitute.For<IAuditProjectionRepository>();
        IDateTimeProvider dateTimeProvider = Substitute.For<IDateTimeProvider>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

        DateTime t1 = DateTime.UtcNow.AddMinutes(-10);
        DateTime t2 = DateTime.UtcNow.AddMinutes(-5);
        DateTime rebuiltAt = DateTime.UtcNow;
        dateTimeProvider.UtcNow.Returns(rebuiltAt);

        StoredEvent e1 = StoredEvent.Create(
            Guid.NewGuid(), "User:1", 1, "UserRegistered", "User", "1", "Users", "{}", null, "1", t1, t1).Value;
        StoredEvent e2 = StoredEvent.Create(
            Guid.NewGuid(), "User:1", 2, "UserProfileUpdated", "User", "1", "Users", "{}", null, "1", t2, t2).Value;
        StoredEvent e3 = StoredEvent.Create(
            Guid.NewGuid(), "Event:9", 1, "EventPublished", "Event", "9", "Events", "{}", null, null, t2, t2).Value;

        eventStore.ReadAllEventsAsync(Arg.Any<CancellationToken>()).Returns([e1, e2, e3]);

        List<EntityTimeline> insertedTimelines = [];
        projectionRepository
            .When(r => r.InsertEntityTimeline(Arg.Any<EntityTimeline>()))
            .Do(call => insertedTimelines.Add(call.Arg<EntityTimeline>()));

        var handler = new RebuildAuditProjectionsCommandHandler(
            eventStore,
            projectionRepository,
            dateTimeProvider,
            unitOfWork);

        // Act
        Result<RebuildAuditProjectionsResponse> result = await handler.Handle(
            new RebuildAuditProjectionsCommand(),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.EventsReplayed.Should().Be(3);
        result.Value.EntitiesProjected.Should().Be(2);
        result.Value.RebuiltOnUtc.Should().Be(rebuiltAt);

        await projectionRepository.Received(1).ClearAllProjectionsAsync(Arg.Any<CancellationToken>());
        projectionRepository.Received(3).InsertAuditEntry(Arg.Any<AuditEntry>());
        insertedTimelines.Should().HaveCount(2);

        EntityTimeline userTimeline = insertedTimelines.Single(t => t.EntityType == "User");
        userTimeline.EventCount.Should().Be(2);
        userTimeline.LatestVersion.Should().Be(2);
        userTimeline.LastEventType.Should().Be("UserProfileUpdated");

        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
