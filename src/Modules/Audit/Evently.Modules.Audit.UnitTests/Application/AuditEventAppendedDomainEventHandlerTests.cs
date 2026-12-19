using Evently.Common.Application.EventBus;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Application.Events.AppendAuditEvent;
using Evently.Modules.Audit.Domain.Projections;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.IntegrationEvents;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Audit.UnitTests.Application;

public class AuditEventAppendedDomainEventHandlerTests : BaseTest
{
    [Fact]
    public async Task Handle_ShouldCreateProjectionsAndPublishIntegrationEvent_WhenFirstEventForEntity()
    {
        // Arrange
        IAuditProjectionRepository projectionRepository = Substitute.For<IAuditProjectionRepository>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();
        IEventBus eventBus = Substitute.For<IEventBus>();

        var storedEventId = Guid.NewGuid();
        DateTime now = DateTime.UtcNow;

        projectionRepository.GetAuditEntryByIdAsync(storedEventId, Arg.Any<CancellationToken>())
            .Returns((AuditEntry?)null);
        projectionRepository.GetEntityTimelineAsync("Event", "evt-1", Arg.Any<CancellationToken>())
            .Returns((EntityTimeline?)null);

        AuditEntry? capturedEntry = null;
        EntityTimeline? capturedTimeline = null;
        projectionRepository
            .When(r => r.InsertAuditEntry(Arg.Any<AuditEntry>()))
            .Do(call => capturedEntry = call.Arg<AuditEntry>());
        projectionRepository
            .When(r => r.InsertEntityTimeline(Arg.Any<EntityTimeline>()))
            .Do(call => capturedTimeline = call.Arg<EntityTimeline>());

        var handler = new AuditEventAppendedDomainEventHandler(projectionRepository, unitOfWork, eventBus);
        var domainEvent = new AuditEventAppendedDomainEvent(
            storedEventId,
            "Event:evt-1",
            1,
            "EventPublished",
            "Event",
            "evt-1",
            "Events",
            "{}",
            null,
            "actor-1",
            now,
            now);

        // Act
        await handler.Handle(domainEvent, CancellationToken.None);

        // Assert
        capturedEntry.Should().NotBeNull();
        capturedEntry!.Id.Should().Be(storedEventId);
        capturedEntry.Version.Should().Be(1);
        capturedTimeline.Should().NotBeNull();
        capturedTimeline!.EntityId.Should().Be("evt-1");
        capturedTimeline.EventCount.Should().Be(1);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await eventBus.Received(1).PublishAsync(
            Arg.Is<AuditEventRecordedIntegrationEvent>(e => e.AuditEventId == storedEventId && e.StreamId == "Event:evt-1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldUpdateExistingTimeline_WhenEntityAlreadyHasTimeline()
    {
        // Arrange
        IAuditProjectionRepository projectionRepository = Substitute.For<IAuditProjectionRepository>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();
        IEventBus eventBus = Substitute.For<IEventBus>();

        var storedEventId = Guid.NewGuid();
        DateTime t1 = DateTime.UtcNow.AddMinutes(-5);
        DateTime t2 = DateTime.UtcNow;

        var existingTimeline = EntityTimeline.Create(
            "Event", "evt-1", "Event:evt-1", 1, "EventPublished", "Events", "actor-1", t1);

        projectionRepository.GetAuditEntryByIdAsync(storedEventId, Arg.Any<CancellationToken>())
            .Returns((AuditEntry?)null);
        projectionRepository.GetEntityTimelineAsync("Event", "evt-1", Arg.Any<CancellationToken>())
            .Returns(existingTimeline);

        var handler = new AuditEventAppendedDomainEventHandler(projectionRepository, unitOfWork, eventBus);
        var domainEvent = new AuditEventAppendedDomainEvent(
            storedEventId,
            "Event:evt-1",
            2,
            "EventRescheduled",
            "Event",
            "evt-1",
            "Events",
            "{}",
            null,
            "actor-2",
            t2,
            t2);

        // Act
        await handler.Handle(domainEvent, CancellationToken.None);

        // Assert
        existingTimeline.EventCount.Should().Be(2);
        existingTimeline.LatestVersion.Should().Be(2);
        existingTimeline.LastEventType.Should().Be("EventRescheduled");
        projectionRepository.DidNotReceive().InsertEntityTimeline(Arg.Any<EntityTimeline>());
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
