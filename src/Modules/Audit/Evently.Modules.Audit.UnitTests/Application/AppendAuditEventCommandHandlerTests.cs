using Evently.Common.Application.Clock;
using Evently.Common.Domain;
using Evently.Modules.Audit.Application.Abstractions.Data;
using Evently.Modules.Audit.Application.Events.AppendAuditEvent;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Audit.UnitTests.Application;

public class AppendAuditEventCommandHandlerTests : BaseTest
{
    [Fact]
    public async Task Handle_ShouldAppendStoredEventAndCommit_WhenCommandIsValid()
    {
        // Arrange
        IAuditEventStore eventStore = Substitute.For<IAuditEventStore>();
        IDateTimeProvider dateTimeProvider = Substitute.For<IDateTimeProvider>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

        DateTime utcNow = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
        dateTimeProvider.UtcNow.Returns(utcNow);

        string streamId = $"Event:{Guid.NewGuid():D}";
        AuditStream stream = AuditStream.Create(streamId).Value;

        eventStore.EventExistsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        eventStore.LoadStreamAsync(streamId, Arg.Any<CancellationToken>()).Returns(stream);

        var handler = new AppendAuditEventCommandHandler(eventStore, dateTimeProvider, unitOfWork);
        var command = new AppendAuditEventCommand(
            streamId,
            "EventPublished",
            "Event",
            "evt-1",
            "Events",
            "{\"title\":\"Launch\"}",
            ActorId: "user-1",
            ExpectedVersion: ExpectedVersion.NoStream);

        // Act
        Result<AppendAuditEventResponse> result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.StreamId.Should().Be(streamId);
        result.Value.Version.Should().Be(1);
        result.Value.RecordedOnUtc.Should().Be(utcNow);

        eventStore.Received(1).Append(Arg.Is<StoredEvent>(e => e.StreamId == streamId && e.Version == 1));
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenEventIdAlreadyExists()
    {
        // Arrange
        IAuditEventStore eventStore = Substitute.For<IAuditEventStore>();
        IDateTimeProvider dateTimeProvider = Substitute.For<IDateTimeProvider>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

        var eventId = Guid.NewGuid();
        eventStore.EventExistsAsync(eventId, Arg.Any<CancellationToken>()).Returns(true);

        var handler = new AppendAuditEventCommandHandler(eventStore, dateTimeProvider, unitOfWork);
        var command = new AppendAuditEventCommand(
            "User:1",
            "UserRegistered",
            "User",
            "1",
            "Users",
            "{}",
            EventId: eventId);

        // Act
        Result<AppendAuditEventResponse> result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AuditErrors.EventAlreadyExists(eventId));
        eventStore.DidNotReceive().Append(Arg.Any<StoredEvent>());
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnConcurrencyConflict_WhenExpectedVersionMismatches()
    {
        // Arrange
        IAuditEventStore eventStore = Substitute.For<IAuditEventStore>();
        IDateTimeProvider dateTimeProvider = Substitute.For<IDateTimeProvider>();
        IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

        DateTime utcNow = DateTime.UtcNow;
        dateTimeProvider.UtcNow.Returns(utcNow);

        StoredEvent existing = StoredEvent.Create(
            Guid.NewGuid(), "Order:1", 1, "OrderCreated", "Order", "1", "Ticketing", "{}", null, null, utcNow, utcNow).Value;
        AuditStream stream = AuditStream.Rehydrate("Order:1", [existing]).Value;

        eventStore.EventExistsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        eventStore.LoadStreamAsync("Order:1", Arg.Any<CancellationToken>()).Returns(stream);

        var handler = new AppendAuditEventCommandHandler(eventStore, dateTimeProvider, unitOfWork);
        var command = new AppendAuditEventCommand(
            "Order:1",
            "OrderCanceled",
            "Order",
            "1",
            "Ticketing",
            "{}",
            ExpectedVersion: 5);

        // Act
        Result<AppendAuditEventResponse> result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Type.Should().Be(ErrorType.Conflict);
        result.Error.Code.Should().Be("Audit.ConcurrencyConflict");
        eventStore.DidNotReceive().Append(Arg.Any<StoredEvent>());
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
