using Evently.Common.Application.Caching;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Orders.CreateOrder;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Ticketing.UnitTests.Orders;

public class CreateOrderCommandHandlerTests : BaseTest
{
    private readonly ICustomerRepository _customerRepository = Substitute.For<ICustomerRepository>();
    private readonly IOrderRepository _orderRepository = Substitute.For<IOrderRepository>();
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly ITicketTypeRepository _ticketTypeRepository = Substitute.For<ITicketTypeRepository>();
    private readonly IPaymentRepository _paymentRepository = Substitute.For<IPaymentRepository>();
    private readonly IPaymentService _paymentService = Substitute.For<IPaymentService>();
    private readonly ICacheService _cacheService = Substitute.For<ICacheService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();

    public CreateOrderCommandHandlerTests()
    {
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task Handle_ShouldRejectStaleCart_WhenAnyEventInCartWasCanceled()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var canceledEvent = Event.Create(Guid.NewGuid(), "Canceled Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        canceledEvent.Cancel();
        var activeEvent = Event.Create(Guid.NewGuid(), "Active Event", "Desc", "Loc", DateTime.UtcNow.AddDays(2), null);

        TicketType canceledTicketType = TicketType.Create(Guid.NewGuid(), canceledEvent.Id, "VIP", 100m, "USD", 10m).Value;
        TicketType activeTicketType = TicketType.Create(Guid.NewGuid(), activeEvent.Id, "GA", 50m, "USD", 10m).Value;

        var staleCart = Cart.CreateDefault(customer.Id);
        staleCart.Items.Add(new CartItem { TicketTypeId = canceledTicketType.Id, Quantity = 1m, Price = 100m, Currency = "USD" });
        staleCart.Items.Add(new CartItem { TicketTypeId = activeTicketType.Id, Quantity = 2m, Price = 50m, Currency = "USD" });

        _customerRepository.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        _cacheService.GetAsync<Cart>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(staleCart);
        _eventRepository.GetForTicketTypesWithShareLockAsync(
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns([activeEvent, canceledEvent]);

        var cartService = new CartService(_cacheService);
        var handler = new CreateOrderCommandHandler(
            _customerRepository,
            _orderRepository,
            _eventRepository,
            _ticketTypeRepository,
            _paymentRepository,
            _paymentService,
            cartService,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork);

        Result result = await handler.Handle(new CreateOrderCommand(customer.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(EventErrors.Canceled(canceledEvent.Id));
        activeTicketType.AvailableQuantity.Should().Be(10m);
        canceledTicketType.AvailableQuantity.Should().Be(10m);
        await _paymentService.DidNotReceive().ChargeAsync(Arg.Any<Money>());
        _orderRepository.DidNotReceive().Insert(Arg.Any<Order>());
        _paymentRepository.DidNotReceive().Insert(Arg.Any<Payment>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(100, "USD", true, true)]
    [InlineData(90, "USD", true, false)]
    [InlineData(100, "EUR", true, false)]
    [InlineData(100, "USD", false, false)]
    public async Task Handle_ShouldCommitOnlyMatchingGatewayCharges(
        decimal amount, string currency, bool hasTransaction, bool shouldCommit)
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var activeEvent = Event.Create(Guid.NewGuid(), "Active Event", "Desc", "Loc", DateTime.UtcNow.AddDays(2), null);
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), activeEvent.Id, "GA", 50m, "USD", 10m).Value;

        var cart = Cart.CreateDefault(customer.Id);
        cart.Items.Add(new CartItem { TicketTypeId = ticketType.Id, Quantity = 2m, Price = 50m, Currency = "USD" });

        _customerRepository.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        _cacheService.GetAsync<Cart>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(cart);
        _eventRepository.GetForTicketTypesWithShareLockAsync(
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns([activeEvent]);
        _ticketTypeRepository.GetWithLockAsync(ticketType.Id, Arg.Any<CancellationToken>()).Returns(ticketType);
        Money total = Money.Create(100m, "USD").Value;
        var transactionId = new PaymentTransactionId(hasTransaction ? Guid.NewGuid() : Guid.Empty);
        _paymentService.ChargeAsync(total).Returns(new PaymentResponse(transactionId, Money.Create(amount, currency).Value));

        var cartService = new CartService(_cacheService);
        var handler = new CreateOrderCommandHandler(
            _customerRepository,
            _orderRepository,
            _eventRepository,
            _ticketTypeRepository,
            _paymentRepository,
            _paymentService,
            cartService,
            Substitute.For<IDateTimeProvider>(),
            _unitOfWork);

        Result result = await handler.Handle(new CreateOrderCommand(customer.Id), CancellationToken.None);

        if (!shouldCommit)
        {
            result.Error.Should().Be(hasTransaction ? OrderErrors.PaymentMismatch : PaymentErrors.MissingTransaction);
            _orderRepository.DidNotReceive().Insert(Arg.Any<Order>());
            _paymentRepository.DidNotReceive().Insert(Arg.Any<Payment>());
            await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
            await _transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
            return;
        }

        result.IsSuccess.Should().BeTrue();
        ticketType.AvailableQuantity.Should().Be(8m);
        _orderRepository.Received(1).Insert(Arg.Is<Order>(o => o.TotalPrice == 100m && o.Status == OrderStatus.Paid));
        _paymentRepository.Received(1).Insert(Arg.Is<Payment>(p => p.Amount == 100m));
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }
}
