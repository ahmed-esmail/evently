using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Orders;

public class OrderTests : BaseTest
{
    [Fact]
    public void Create_ShouldRaiseDomainEvent_WhenOrderIsCreated()
    {
        //Arrange
        var customer = Customer.Create(
            Guid.NewGuid(),
            Faker.Internet.Email(),
            Faker.Name.FirstName(),
            Faker.Name.LastName());

        //Act
        Result<Order> result = Order.Create(customer, DateTime.UnixEpoch);

        //Assert
        OrderCreatedDomainEvent domainEvent =
            AssertDomainEventWasPublished<OrderCreatedDomainEvent>(result.Value);

        domainEvent.OrderId.Should().Be(result.Value.Id);
    }

    [Fact]
    public void IssueTicket_ShouldReturnFailure_WhenTicketAlreadyIssued()
    {
        //Arrange
        var customer = Customer.Create(
            Guid.NewGuid(),
            Faker.Internet.Email(),
            Faker.Name.FirstName(),
            Faker.Name.LastName());

        Result<Order> result = Order.Create(customer, DateTime.UnixEpoch);

        result.Value.IssueTickets();
        Order order = result.Value;

        //Act
        Result issueTicketsResult = order.IssueTickets();

        //Assert
        issueTicketsResult.Error.Should().Be(OrderErrors.TicketsAlreadyIssues);
    }

    [Fact]
    public void IssueTicket_ShouldRaiseDomainEvent_WhenTicketIsIssued()
    {
        //Arrange
        var customer = Customer.Create(
            Guid.NewGuid(),
            Faker.Internet.Email(),
            Faker.Name.FirstName(),
            Faker.Name.LastName());

        Result<Order> result = Order.Create(customer, DateTime.UnixEpoch);

        //Act
        result.Value.IssueTickets();

        //Assert
        OrderTicketsIssuedDomainEvent domainEvent =
            AssertDomainEventWasPublished<OrderTicketsIssuedDomainEvent>(result.Value);

        domainEvent.OrderId.Should().Be(result.Value.Id);
    }

    [Fact]
    public void AddItem_ShouldReturnFailure_WhenQuantityIsFractional()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 100m, "USD", 10m).Value;

        Result result = order.AddItem(ticketType, 0.01m, 100m, "USD");

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(OrderErrors.InvalidQuantity);
    }

    [Fact]
    public void AddItem_ShouldReturnFailure_WhenCurrenciesDoNotMatch()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        TicketType usdTicket = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "USD Ticket", 50m, "USD", 10m).Value;
        TicketType eurTicket = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "EUR Ticket", 50m, "EUR", 10m).Value;

        Result first = order.AddItem(usdTicket, 1m, 50m, "USD");
        Result second = order.AddItem(eurTicket, 1m, 50m, "EUR");

        first.IsSuccess.Should().BeTrue();
        second.IsFailure.Should().BeTrue();
        second.Error.Should().Be(OrderErrors.CurrencyMismatch);
    }

    [Fact]
    public void MarkAsPaid_ShouldTransitionStatusToPaid()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);

        order.MarkAsPaid();

        order.Status.Should().Be(OrderStatus.Paid);
    }
}
