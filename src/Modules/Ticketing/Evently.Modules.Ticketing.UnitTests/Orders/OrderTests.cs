using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Tickets;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Orders;

public class OrderTests : BaseTest
{
    private static readonly DateTime Now = DateTime.UnixEpoch;
    private static readonly Money Total = Money.Create(100m, "USD").Value;
    private static readonly TicketQuantity Two = TicketQuantity.Create(2).Value;
    private readonly TicketType _type = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", 50m, "USD", 10).Value;
    private readonly Order _order = Order.Create(Customer.Create(Guid.NewGuid(), "a@example.com", "A", "B"), Now);

    [Fact]
    public void Create_ShouldStartPendingAndRaiseDomainEvent()
    {
        _order.Status.Should().Be(OrderStatus.Pending);
        _order.CreatedAtUtc.Should().Be(Now);
        AssertDomainEventWasPublished<OrderCreatedDomainEvent>(_order).OrderId.Should().Be(_order.Id);
        _order.BeginPayment().Error.Should().Be(OrderErrors.Empty);
        _order.MarkAsPaid(Total).Error.Should().Be(OrderErrors.InvalidStatus);
        _order.RecordRefund(1).Error.Should().Be(OrderErrors.InvalidStatus);
        Issue().Error.Should().Be(OrderErrors.InvalidStatus);
        _order.TicketsIssued.Should().BeFalse();
    }

    [Fact]
    public void AddItem_ShouldRejectMixedCurrenciesWithoutChangingTheOrder()
    {
        TicketType other = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 75m, "EUR", 10).Value;
        _order.AddItem(_type, Two).IsSuccess.Should().BeTrue();
        _order.AddItem(other, Two).Error.Should().Be(OrderErrors.CurrencyMismatch);
        _order.OrderItems.Should().ContainSingle();
        _order.TotalPrice.Should().Be(100m);
        _order.Currency.Should().Be("USD");
    }

    [Fact]
    public void BeginPayment_ShouldFreezeItemsAndRequireTheExactCharge()
    {
        _order.AddItem(_type, Two);
        _order.BeginPayment().IsSuccess.Should().BeTrue();
        _order.AddItem(_type, Two).Error.Should().Be(OrderErrors.InvalidStatus);
        _order.MarkAsPaid(Money.Create(50m, "USD").Value).Error.Should().Be(OrderErrors.PaymentMismatch);
        _order.MarkAsPaid(Money.Create(100m, "EUR").Value).Error.Should().Be(OrderErrors.PaymentMismatch);
        _order.Status.Should().Be(OrderStatus.PaymentPending);
        Issue().Error.Should().Be(OrderErrors.InvalidStatus);
        _order.MarkAsPaid(Total).IsSuccess.Should().BeTrue();
        _order.Status.Should().Be(OrderStatus.Paid);
        _order.MarkAsPaid(Total).Error.Should().Be(OrderErrors.InvalidStatus);
        _order.Cancel().Error.Should().Be(OrderErrors.InvalidStatus);
        _order.Expire().Error.Should().Be(OrderErrors.InvalidStatus);
        _order.MarkPaymentFailed().Error.Should().Be(OrderErrors.InvalidStatus);
    }

    [Theory]
    [InlineData(OrderStatus.Canceled)]
    [InlineData(OrderStatus.Expired)]
    [InlineData(OrderStatus.PaymentFailed)]
    public void UnpaidTerminalOrders_ShouldRejectFurtherChanges(OrderStatus status)
    {
        _order.AddItem(_type, Two);
        if (status == OrderStatus.PaymentFailed)
        {
            _order.BeginPayment();
            _order.MarkPaymentFailed().IsSuccess.Should().BeTrue();
        }
        else if (status == OrderStatus.Expired)
        {
            _order.Expire().IsSuccess.Should().BeTrue();
        }
        else
        {
            _order.Cancel().IsSuccess.Should().BeTrue();
        }

        _order.ClearDomainEvents();
        _order.AddItem(_type, Two).IsFailure.Should().BeTrue();
        _order.BeginPayment().IsFailure.Should().BeTrue();
        _order.MarkAsPaid(Total).IsFailure.Should().BeTrue();
        Issue().IsFailure.Should().BeTrue();
        _order.Status.Should().Be(status);
        _order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void IssueTickets_ShouldCreateExactlyThePaidQuantityOnce()
    {
        Pay();
        IReadOnlyCollection<Ticket> tickets = Issue().Value;
        tickets.Should().HaveCount(2).And.OnlyContain(ticket => ticket.CreatedAtUtc == Now && ticket.OrderId == _order.Id);
        _order.TicketsIssued.Should().BeTrue();
        Issue().Error.Should().Be(OrderErrors.TicketsAlreadyIssued);
        AssertDomainEventWasPublished<OrderTicketsIssuedDomainEvent>(_order).OrderId.Should().Be(_order.Id);
        _order.RecordRefund(100m).IsSuccess.Should().BeTrue();
        _order.TicketsIssued.Should().BeTrue();
        _order.Status.Should().Be(OrderStatus.Refunded);
    }

    [Fact]
    public void FullRefund_ShouldBlockDelayedIssuanceAndFurtherRefunds()
    {
        Pay();
        _order.RecordRefund(101m).IsFailure.Should().BeTrue();
        _order.RecordRefund(0).IsFailure.Should().BeTrue();
        _order.Status.Should().Be(OrderStatus.Paid);
        _order.RecordRefund(25m).IsSuccess.Should().BeTrue();
        _order.Status.Should().Be(OrderStatus.PartiallyRefunded);
        _order.RecordRefund(100m).IsSuccess.Should().BeTrue();
        _order.Status.Should().Be(OrderStatus.Refunded);
        _order.RecordRefund(100m).IsFailure.Should().BeTrue();
        Issue().Error.Should().Be(OrderErrors.InvalidStatus);
        _order.TicketsIssued.Should().BeFalse();
    }

    private void Pay()
    {
        _order.AddItem(_type, Two);
        _order.BeginPayment();
        _order.MarkAsPaid(Total);
    }

    private Result<IReadOnlyCollection<Ticket>> Issue() =>
        _order.IssueTickets(new Dictionary<Guid, TicketType> { [_type.Id] = _type }, Now);
}
