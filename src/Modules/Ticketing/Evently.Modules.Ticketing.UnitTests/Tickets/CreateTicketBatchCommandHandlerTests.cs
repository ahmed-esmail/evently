using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Tickets.CreateTicketBatch;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Tickets;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Ticketing.UnitTests.Tickets;

public class CreateTicketBatchCommandHandlerTests : BaseTest
{
    private readonly IOrderRepository _orderRepository = Substitute.For<IOrderRepository>();
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly ITicketTypeRepository _ticketTypeRepository = Substitute.For<ITicketTypeRepository>();
    private readonly ITicketRepository _ticketRepository = Substitute.For<ITicketRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();

    public CreateTicketBatchCommandHandlerTests()
    {
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task Handle_ShouldIssueOnlyNonCanceledEventTickets_WhenOneEventInMixedOrderWasCanceledBeforeIssuance()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        canceledEvent.Cancel();
        var activeEvent = Event.Create(Guid.NewGuid(), "Event B", "Desc", "Loc", DateTime.UtcNow.AddDays(2), null);

        TicketType canceledTicketType = TicketType.Create(Guid.NewGuid(), canceledEvent.Id, "VIP", 100m, "USD", 10m).Value;
        TicketType activeTicketType = TicketType.Create(Guid.NewGuid(), activeEvent.Id, "GA", 50m, "USD", 10m).Value;

        var order = Order.Create(customer, DateTime.UnixEpoch);
        order.AddItem(canceledTicketType, TicketQuantity.Create(2m).Value);
        order.AddItem(activeTicketType, TicketQuantity.Create(3m).Value);

        order.BeginPayment();
        order.MarkAsPaid(Money.Create(350m, "USD").Value);
        order.RecordRefund(200m);

        List<Ticket> insertedTickets = [];
        _orderRepository.GetWithLockAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        _eventRepository.GetForTicketTypesWithShareLockAsync(
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns([canceledEvent, activeEvent]);
        _ticketTypeRepository.GetByIdsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType>
            {
                [canceledTicketType.Id] = canceledTicketType,
                [activeTicketType.Id] = activeTicketType
            });
        _ticketRepository.When(r => r.InsertRange(Arg.Any<IEnumerable<Ticket>>()))
            .Do(callInfo => insertedTickets.AddRange(callInfo.Arg<IEnumerable<Ticket>>()));

        var handler = new CreateTicketBatchCommandHandler(
            _orderRepository,
            _eventRepository,
            _ticketTypeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork);

        Result result = await handler.Handle(new CreateTicketBatchCommand(order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.TicketsIssued.Should().BeTrue();
        insertedTickets.Should().HaveCount(3);
        insertedTickets.Should().OnlyContain(t => t.EventId == activeEvent.Id && t.TicketTypeId == activeTicketType.Id);
        AssertDomainEventWasPublished<OrderTicketsIssuedDomainEvent>(order).OrderId.Should().Be(order.Id);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldNotIssueAnyTickets_WhenAllEventsInOrderWereCanceledBeforeIssuance()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        canceledEvent.Cancel();
        TicketType canceledTicketType = TicketType.Create(Guid.NewGuid(), canceledEvent.Id, "VIP", 100m, "USD", 10m).Value;

        var order = Order.Create(customer, DateTime.UnixEpoch);
        order.AddItem(canceledTicketType, TicketQuantity.Create(2m).Value);
        order.BeginPayment();
        order.MarkAsPaid(Money.Create(200m, "USD").Value);
        order.ClearDomainEvents();

        _orderRepository.GetWithLockAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        _eventRepository.GetForTicketTypesWithShareLockAsync(
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns([canceledEvent]);
        _ticketTypeRepository.GetByIdsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType>
            {
                [canceledTicketType.Id] = canceledTicketType
            });

        var handler = new CreateTicketBatchCommandHandler(
            _orderRepository,
            _eventRepository,
            _ticketTypeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork);

        Result result = await handler.Handle(new CreateTicketBatchCommand(order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.TicketsIssued.Should().BeFalse();
        order.DomainEvents.Should().BeEmpty();
        _ticketRepository.DidNotReceive().InsertRange(Arg.Any<IEnumerable<Ticket>>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnFailure_WhenOrderTicketsWereAlreadyIssued()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        TicketType type = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 100m, "USD", 10m).Value;
        order.AddItem(type, TicketQuantity.Create(1).Value);
        order.BeginPayment();
        order.MarkAsPaid(Money.Create(100m, "USD").Value);
        order.IssueTickets(new Dictionary<Guid, TicketType> { [type.Id] = type }, DateTime.UnixEpoch);

        _orderRepository.GetWithLockAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);

        var handler = new CreateTicketBatchCommandHandler(
            _orderRepository,
            _eventRepository,
            _ticketTypeRepository,
            _ticketRepository,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork);

        Result result = await handler.Handle(new CreateTicketBatchCommand(order.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(OrderErrors.TicketsAlreadyIssued);
        await _transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }
}
