using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Payments.RefundPaymentsForEvent;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Ticketing.UnitTests.Payments;

public class RefundPaymentsForEventCommandHandlerTests : BaseTest
{
    private readonly IOrderRepository _orderRepository = Substitute.For<IOrderRepository>();
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly IPaymentRepository _paymentRepository = Substitute.For<IPaymentRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();

    public RefundPaymentsForEventCommandHandlerTests()
    {
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task Handle_ShouldRefundOnlyCanceledEventPaidTotal_WhenOrderContainsMultipleEventsAndLines()
    {
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        Order order = CreatePaidOrder(customer, 295m);
        // Mixed-event order: Event A had two lines totaling 175 (2x50 + 1x75), Event B had 120 -> total payment 295.
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(295m, "USD").Value, DateTime.UnixEpoch);

        _eventRepository.GetWithShareLockAsync(canceledEvent.Id, Arg.Any<CancellationToken>())
            .Returns(canceledEvent);
        _paymentRepository.GetUnrefundedBatchForEventWithLockAsync(canceledEvent, Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns([new EventPayment(payment, 175m)]);

        var handler = new RefundPaymentsForEventCommandHandler(
            _eventRepository, _paymentRepository, _orderRepository, Substitute.For<IDateTimeProvider>(), _unitOfWork);

        Result result = await handler.Handle(new RefundPaymentsForEventCommand(canceledEvent.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        payment.AmountRefunded.Should().Be(175m);
        payment.RemainingAmount.Should().Be(120m);
        payment.HasEventRefund(canceledEvent.Id).Should().BeTrue();
        AssertDomainEventWasPublished<PaymentPartiallyRefundedDomainEvent>(payment).RefundAmount.Should().Be(175m);
        AssertDomainEventWasPublished<EventPaymentsRefundedDomainEvent>(canceledEvent).EventId.Should().Be(canceledEvent.Id);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldBeIdempotent_WhenRetriedForSameEvent()
    {
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        Order order = CreatePaidOrder(customer, 300m);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);

        _eventRepository.GetWithShareLockAsync(canceledEvent.Id, Arg.Any<CancellationToken>())
            .Returns(canceledEvent);
        _paymentRepository.GetUnrefundedBatchForEventWithLockAsync(canceledEvent, Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns([new EventPayment(payment, 100m)]);

        var handler = new RefundPaymentsForEventCommandHandler(
            _eventRepository, _paymentRepository, _orderRepository, Substitute.For<IDateTimeProvider>(), _unitOfWork);

        Result firstResult = await handler.Handle(new RefundPaymentsForEventCommand(canceledEvent.Id), CancellationToken.None);
        payment.ClearDomainEvents();

        Result secondResult = await handler.Handle(new RefundPaymentsForEventCommand(canceledEvent.Id), CancellationToken.None);

        firstResult.IsSuccess.Should().BeTrue();
        secondResult.IsSuccess.Should().BeTrue();
        payment.AmountRefunded.Should().Be(100m);
        payment.RemainingAmount.Should().Be(200m);
        payment.DomainEvents.Should().BeEmpty();
        payment.EventRefunds.Should().HaveCount(1);
    }

    [Fact]
    public async Task Handle_ShouldCapByRemainingBalance_WhenPaymentAlreadyHasPartialRefund()
    {
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        Order order = CreatePaidOrder(customer, 300m);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);
        payment.Refund(240m, DateTime.UnixEpoch);
        payment.ClearDomainEvents();

        _eventRepository.GetWithShareLockAsync(canceledEvent.Id, Arg.Any<CancellationToken>())
            .Returns(canceledEvent);
        _paymentRepository.GetUnrefundedBatchForEventWithLockAsync(canceledEvent, Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns([new EventPayment(payment, 100m)]);

        var handler = new RefundPaymentsForEventCommandHandler(
            _eventRepository, _paymentRepository, _orderRepository, Substitute.For<IDateTimeProvider>(), _unitOfWork);

        Result result = await handler.Handle(new RefundPaymentsForEventCommand(canceledEvent.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        payment.AmountRefunded.Should().Be(300m);
        payment.RemainingAmount.Should().Be(decimal.Zero);
        AssertDomainEventWasPublished<PaymentRefundedDomainEvent>(payment).RefundAmount.Should().Be(60m);
    }

    [Fact]
    public async Task Handle_ShouldDistributeEventRefundAcrossMultiplePaymentsForSameOrder()
    {
        var canceledEvent = Event.Create(Guid.NewGuid(), "Event A", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        Order order = CreatePaidOrder(customer, 200m);
        var firstPayment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);
        var secondPayment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);

        _eventRepository.GetWithShareLockAsync(canceledEvent.Id, Arg.Any<CancellationToken>())
            .Returns(canceledEvent);
        _paymentRepository.GetUnrefundedBatchForEventWithLockAsync(canceledEvent, Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns([new EventPayment(firstPayment, 150m), new EventPayment(secondPayment, 150m)]);

        var handler = new RefundPaymentsForEventCommandHandler(
            _eventRepository, _paymentRepository, _orderRepository, Substitute.For<IDateTimeProvider>(), _unitOfWork);

        Result result = await handler.Handle(new RefundPaymentsForEventCommand(canceledEvent.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        firstPayment.AmountRefunded.Should().Be(100m);
        secondPayment.AmountRefunded.Should().Be(50m);
        order.Status.Should().Be(OrderStatus.PartiallyRefunded);
    }

    private Order CreatePaidOrder(Customer customer, decimal amount)
    {
        var order = Order.Create(customer, DateTime.UnixEpoch);
        TicketType type = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", amount, "USD", 10).Value;
        order.AddItem(type, TicketQuantity.Create(1).Value);
        order.BeginPayment();
        order.MarkAsPaid(Money.Create(amount, "USD").Value);
        _orderRepository.GetByIdsWithLockAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, Order> { [order.Id] = order });
        return order;
    }
}
