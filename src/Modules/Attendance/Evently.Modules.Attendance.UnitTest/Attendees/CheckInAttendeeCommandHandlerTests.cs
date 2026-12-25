using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Attendance.Application.Abstractions.Data;
using Evently.Modules.Attendance.Application.Attendees.CheckInAttendee;
using Evently.Modules.Attendance.Domain.Attendees;
using Evently.Modules.Attendance.Domain.Events;
using Evently.Modules.Attendance.Domain.Tickets;
using Evently.Modules.Attendance.UnitTests.Abstractions;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Evently.Modules.Attendance.UnitTests.Attendees;

public class CheckInAttendeeCommandHandlerTests : BaseTest
{
    private readonly IAttendeeRepository _attendeeRepository = Substitute.For<IAttendeeRepository>();
    private readonly ITicketRepository _ticketRepository = Substitute.For<ITicketRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();
    private readonly ILogger<CheckInAttendeeCommandCommandHandler> _logger =
        NullLogger<CheckInAttendeeCommandCommandHandler>.Instance;

    public CheckInAttendeeCommandHandlerTests()
    {
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task Handle_ShouldLockTicketInTransactionAndSucceed_WhenTicketIsUnusedAndOwnedByAttendee()
    {
        var attendee = Attendee.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Person.FirstName, Faker.Person.LastName);
        var @event = Event.Create(Guid.NewGuid(), "Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var ticket = Ticket.Create(Guid.NewGuid(), attendee, @event, "tc_valid");
        ticket.ClearDomainEvents();

        _attendeeRepository.GetAsync(attendee.Id, Arg.Any<CancellationToken>()).Returns(attendee);
        _ticketRepository.GetWithLockAsync(ticket.Id, Arg.Any<CancellationToken>()).Returns(ticket);

        var handler = new CheckInAttendeeCommandCommandHandler(
            _attendeeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork,
            _logger);

        Result result = await handler.Handle(new CheckInAttendeeCommand(attendee.Id, ticket.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        ticket.UsedAtUtc.Should().NotBeNull();
        AssertDomainEventWasPublished<AttendeeCheckedInDomainEvent>(attendee).EventId.Should().Be(@event.Id);
        AssertDomainEventWasPublished<TicketUsedDomainEvent>(ticket).TicketId.Should().Be(ticket.Id);
        await _ticketRepository.Received(1).GetWithLockAsync(ticket.Id, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnDuplicateErrorAndPersistDomainEvent_WhenTicketIsAlreadyUsed()
    {
        var attendee = Attendee.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Person.FirstName, Faker.Person.LastName);
        var @event = Event.Create(Guid.NewGuid(), "Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var ticket = Ticket.Create(Guid.NewGuid(), attendee, @event, "tc_dup");
        ticket.MarkAsUsed(DateTime.UnixEpoch);
        ticket.ClearDomainEvents();

        _attendeeRepository.GetAsync(attendee.Id, Arg.Any<CancellationToken>()).Returns(attendee);
        _ticketRepository.GetWithLockAsync(ticket.Id, Arg.Any<CancellationToken>()).Returns(ticket);

        var handler = new CheckInAttendeeCommandCommandHandler(
            _attendeeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork,
            _logger);

        Result result = await handler.Handle(new CheckInAttendeeCommand(attendee.Id, ticket.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(TicketErrors.DuplicateCheckIn);
        DuplicateCheckInAttemptedDomainEvent domainEvent =
            AssertDomainEventWasPublished<DuplicateCheckInAttemptedDomainEvent>(attendee);
        domainEvent.TicketId.Should().Be(ticket.Id);
        domainEvent.TicketCode.Should().Be("tc_dup");
        ticket.DomainEvents.Should().BeEmpty();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnInvalidErrorAndPersistDomainEvent_WhenTicketBelongsToDifferentAttendee()
    {
        var attendee = Attendee.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Person.FirstName, Faker.Person.LastName);
        var otherAttendee = Attendee.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Person.FirstName, Faker.Person.LastName);
        var @event = Event.Create(Guid.NewGuid(), "Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var ticket = Ticket.Create(Guid.NewGuid(), otherAttendee, @event, "tc_invalid");
        ticket.ClearDomainEvents();

        _attendeeRepository.GetAsync(attendee.Id, Arg.Any<CancellationToken>()).Returns(attendee);
        _ticketRepository.GetWithLockAsync(ticket.Id, Arg.Any<CancellationToken>()).Returns(ticket);

        var handler = new CheckInAttendeeCommandCommandHandler(
            _attendeeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork,
            _logger);

        Result result = await handler.Handle(new CheckInAttendeeCommand(attendee.Id, ticket.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(TicketErrors.InvalidCheckIn);
        InvalidCheckInAttemptedDomainEvent domainEvent =
            AssertDomainEventWasPublished<InvalidCheckInAttemptedDomainEvent>(attendee);
        domainEvent.TicketId.Should().Be(ticket.Id);
        domainEvent.TicketCode.Should().Be("tc_invalid");
        ticket.UsedAtUtc.Should().BeNull();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFoundWithoutCommitting_WhenTicketDoesNotExist()
    {
        var attendee = Attendee.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Person.FirstName, Faker.Person.LastName);
        var missingTicketId = Guid.NewGuid();

        _attendeeRepository.GetAsync(attendee.Id, Arg.Any<CancellationToken>()).Returns(attendee);
        _ticketRepository.GetWithLockAsync(missingTicketId, Arg.Any<CancellationToken>()).Returns((Ticket?)null);

        var handler = new CheckInAttendeeCommandCommandHandler(
            _attendeeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork,
            _logger);

        Result result = await handler.Handle(new CheckInAttendeeCommand(attendee.Id, missingTicketId), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(TicketErrors.NotFound);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }
}
