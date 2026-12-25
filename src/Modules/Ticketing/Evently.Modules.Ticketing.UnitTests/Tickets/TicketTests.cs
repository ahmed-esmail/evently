using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Tickets;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Tickets;

public class TicketTests : BaseTest
{
    [Fact]
    public void Create_ShouldRaiseDomainEvent_WhenTicketIsCreated()
    {
        Ticket ticket = IssueTicket();

        AssertDomainEventWasPublished<TicketCreatedDomainEvent>(ticket).TicketId.Should().Be(ticket.Id);
    }

    [Fact]
    public void Archive_ShouldRaiseDomainEvent_WhenTicketIsArchived()
    {
        Ticket ticket = IssueTicket();

        ticket.Archive();

        AssertDomainEventWasPublished<TicketArchivedDomainEvent>(ticket).TicketId.Should().Be(ticket.Id);
    }

    private static Ticket IssueTicket()
    {
        var customer = Customer.Create(Guid.NewGuid(), "a@example.com", "A", "B");
        var order = Order.Create(customer, DateTime.UnixEpoch);
        TicketType type = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 100m, "USD", 10).Value;
        order.AddItem(type, TicketQuantity.Create(1).Value);
        order.BeginPayment();
        order.MarkAsPaid(Money.Create(100m, "USD").Value);

        return order.IssueTickets(
            new Dictionary<Guid, TicketType> { [type.Id] = type }, DateTime.UnixEpoch).Value.Single();
    }
}
