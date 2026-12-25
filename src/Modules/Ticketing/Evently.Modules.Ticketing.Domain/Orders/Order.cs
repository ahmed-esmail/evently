using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;

namespace Evently.Modules.Ticketing.Domain.Orders;

public sealed class Order : Entity
{
    private readonly List<OrderItem> _orderItems = [];

    private Order()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public OrderStatus Status { get; private set; }

    public decimal TotalPrice { get; private set; }

    public string Currency { get; private set; }

    public bool TicketsIssued { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<OrderItem> OrderItems => _orderItems.ToList();

    public static Order Create(Customer customer, DateTime utcNow)
    {
        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            Status = OrderStatus.Pending,
            CreatedAtUtc = utcNow
        };

        order.Raise(new OrderCreatedDomainEvent(order.Id));

        return order;
    }

    public Result AddItem(TicketType ticketType, decimal quantity, decimal price, string currency)
    {
        if (quantity <= decimal.Zero || decimal.Truncate(quantity) != quantity)
        {
            return Result.Failure(OrderErrors.InvalidQuantity);
        }

        if (!string.IsNullOrEmpty(Currency) &&
            !string.Equals(Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(OrderErrors.CurrencyMismatch);
        }

        var orderItem = OrderItem.Create(Id, ticketType.Id, quantity, price, currency);

        _orderItems.Add(orderItem);

        TotalPrice = _orderItems.Sum(o => o.Price);
        Currency = currency;

        return Result.Success();
    }

    public void MarkAsPaid()
    {
        Status = OrderStatus.Paid;
    }

    public Result IssueTickets()
    {
        if (TicketsIssued)
        {
            return Result.Failure(OrderErrors.TicketsAlreadyIssues);
        }

        TicketsIssued = true;

        Raise(new OrderTicketsIssuedDomainEvent(Id));

        return Result.Success();
    }
}
