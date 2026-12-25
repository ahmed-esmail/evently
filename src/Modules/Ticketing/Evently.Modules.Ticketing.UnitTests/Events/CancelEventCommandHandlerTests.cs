using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Events.CancelEvent;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Ticketing.UnitTests.Events;

public class CancelEventCommandHandlerTests : BaseTest
{
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();

    public CancelEventCommandHandlerTests()
    {
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task Handle_ShouldLockEventInTransactionAndCancel_WhenEventExists()
    {
        var @event = Event.Create(Guid.NewGuid(), "Concert", "Desc", "Venue", DateTime.UtcNow.AddDays(5), null);
        _eventRepository.GetWithLockAsync(@event.Id, Arg.Any<CancellationToken>()).Returns(@event);

        var handler = new CancelEventCommandHandler(_eventRepository, _unitOfWork);

        Result result = await handler.Handle(new CancelEventCommand(@event.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        @event.Canceled.Should().BeTrue();
        AssertDomainEventWasPublished<EventCanceledDomainEvent>(@event).EventId.Should().Be(@event.Id);
        await _eventRepository.Received(1).GetWithLockAsync(@event.Id, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }
}
