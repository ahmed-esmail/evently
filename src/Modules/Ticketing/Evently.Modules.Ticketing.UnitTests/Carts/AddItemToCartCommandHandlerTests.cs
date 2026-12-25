using Evently.Common.Application.Caching;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Carts.AddItemToCart;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Evently.Modules.Ticketing.UnitTests.Carts;

public class AddItemToCartCommandHandlerTests : BaseTest
{
    private readonly ICustomerRepository _customerRepository = Substitute.For<ICustomerRepository>();
    private readonly ITicketTypeRepository _ticketTypeRepository = Substitute.For<ITicketTypeRepository>();
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly ICacheService _cacheService = Substitute.For<ICacheService>();

    [Fact]
    public async Task Handle_ShouldReturnFailure_WhenEventIsCanceled()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var @event = Event.Create(Guid.NewGuid(), "Canceled Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        @event.Cancel();
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), @event.Id, "VIP", 100m, "USD", 10m).Value;

        _customerRepository.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        _ticketTypeRepository.GetAsync(ticketType.Id, Arg.Any<CancellationToken>()).Returns(ticketType);
        _eventRepository.GetAsync(@event.Id, Arg.Any<CancellationToken>()).Returns(@event);

        var cartService = new CartService(_cacheService);
        var handler = new AddItemToCartCommandHandler(
            _customerRepository,
            _ticketTypeRepository,
            _eventRepository,
            cartService);

        Result result = await handler.Handle(new AddItemToCartCommand(customer.Id, ticketType.Id, 1m), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(EventErrors.Canceled(@event.Id));
        await _cacheService.DidNotReceive().SetAsync(
            Arg.Any<string>(),
            Arg.Any<Cart>(),
            Arg.Any<TimeSpan?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldReturnSuccess_WhenEventIsActive()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var @event = Event.Create(Guid.NewGuid(), "Active Event", "Desc", "Loc", DateTime.UtcNow.AddDays(1), null);
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), @event.Id, "VIP", 100m, "USD", 10m).Value;

        _customerRepository.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        _ticketTypeRepository.GetAsync(ticketType.Id, Arg.Any<CancellationToken>()).Returns(ticketType);
        _eventRepository.GetAsync(@event.Id, Arg.Any<CancellationToken>()).Returns(@event);
        _cacheService.GetAsync<Cart>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Cart?)null);

        var cartService = new CartService(_cacheService);
        var handler = new AddItemToCartCommandHandler(
            _customerRepository,
            _ticketTypeRepository,
            _eventRepository,
            cartService);

        Result result = await handler.Handle(new AddItemToCartCommand(customer.Id, ticketType.Id, 2m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _cacheService.Received(1).SetAsync(
            Arg.Any<string>(),
            Arg.Is<Cart>(c => c.Items.Count == 1 && c.Items[0].TicketTypeId == ticketType.Id && c.Items[0].Quantity == 2m),
            Arg.Any<TimeSpan?>(),
            Arg.Any<CancellationToken>());
    }
}
