using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Tickets;

namespace Evently.Modules.Ticketing.Domain.Orders;

public sealed class Order : Entity
{
    private readonly List<OrderItem> _orderItems = [];

    private Order()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid? IdempotencyKey { get; private set; }

    public OrderStatus Status { get; private set; }

    public decimal TotalPrice { get; private set; }

    public string Currency { get; private set; }

    public bool TicketsIssued { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<OrderItem> OrderItems => _orderItems.ToList();

    public static Order Create(Customer customer, DateTime utcNow, Guid? idempotencyKey = null)
    {
        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            IdempotencyKey = idempotencyKey is { } key && key != Guid.Empty ? key : null,
            Status = OrderStatus.Pending,
            CreatedAtUtc = utcNow
        };

        order.Raise(new OrderCreatedDomainEvent(order.Id));

        return order;
    }

    public Result AddItem(TicketType ticketType, TicketQuantity quantity)
    {
        if (Status != OrderStatus.Pending)
        {
            return Result.Failure(OrderErrors.InvalidStatus);
        }

        Result<Money> price = Money.Create(ticketType.Price, ticketType.Currency);
        if (price.IsFailure)
        {
            return Result.Failure(price.Error);
        }

        Money unitPrice = price.Value;
        if (_orderItems.Count > 0 && Currency != unitPrice.Currency)
        {
            return Result.Failure(OrderErrors.CurrencyMismatch);
        }

        Result<Money> lineTotal = unitPrice.Multiply(quantity);
        if (lineTotal.IsFailure)
        {
            return Result.Failure(lineTotal.Error);
        }

        if (TotalPrice > decimal.MaxValue - lineTotal.Value.Amount)
        {
            return Result.Failure(Error.Problem("Money.Overflow", "The total amount is too large."));
        }

        _orderItems.Add(OrderItem.Create(Id, ticketType.Id, quantity, unitPrice, lineTotal.Value));
        TotalPrice += lineTotal.Value.Amount;
        Currency = unitPrice.Currency;

        return Result.Success();
    }

    public Result<Money> BeginPayment()
    {
        if (Status != OrderStatus.Pending)
        {
            return Result.Failure<Money>(OrderErrors.InvalidStatus);
        }

        if (_orderItems.Count == 0)
        {
            return Result.Failure<Money>(OrderErrors.Empty);
        }

        Result<Money> total = Money.Create(TotalPrice, Currency);
        if (total.IsSuccess)
        {
            Status = OrderStatus.PaymentPending;
        }

        return total;
    }

    public Result MarkAsPaid(Money charged)
    {
        if (Status != OrderStatus.PaymentPending)
        {
            return Result.Failure(OrderErrors.InvalidStatus);
        }

        if (charged.Amount != TotalPrice || charged.Currency != Currency)
        {
            return Result.Failure(OrderErrors.PaymentMismatch);
        }

        Status = OrderStatus.Paid;
        return Result.Success();
    }

    public Result MarkPaymentFailed() => Transition(OrderStatus.PaymentPending, OrderStatus.PaymentFailed);

    public Result Cancel() => Transition(OrderStatus.Pending, OrderStatus.Canceled);

    public Result Expire() => Transition(OrderStatus.Pending, OrderStatus.Expired);

    public Result RecordRefund(decimal totalRefunded)
    {
        if (Status is not (OrderStatus.Paid or OrderStatus.PartiallyRefunded))
        {
            return Result.Failure(OrderErrors.InvalidStatus);
        }

        if (totalRefunded <= 0 || totalRefunded > TotalPrice)
        {
            return Result.Failure(Error.Problem("Order.InvalidRefund", "The refund total is outside the order balance."));
        }

        Status = totalRefunded == TotalPrice ? OrderStatus.Refunded : OrderStatus.PartiallyRefunded;
        return Result.Success();
    }

    public Result<IReadOnlyCollection<Ticket>> IssueTickets(
        IReadOnlyDictionary<Guid, TicketType> activeTicketTypes,
        DateTime utcNow)
    {
        if (TicketsIssued)
        {
            return Result.Failure<IReadOnlyCollection<Ticket>>(OrderErrors.TicketsAlreadyIssued);
        }

        if (Status is not (OrderStatus.Paid or OrderStatus.PartiallyRefunded))
        {
            return Result.Failure<IReadOnlyCollection<Ticket>>(OrderErrors.InvalidStatus);
        }

        List<Ticket> tickets = [];
        foreach (OrderItem item in _orderItems)
        {
            if (!activeTicketTypes.TryGetValue(item.TicketTypeId, out TicketType? ticketType))
            {
                continue;
            }

            if (ticketType.Id != item.TicketTypeId)
            {
                return Result.Failure<IReadOnlyCollection<Ticket>>(TicketTypeErrors.NotFound(item.TicketTypeId));
            }

            Result<TicketQuantity> quantity = TicketQuantity.Create(item.Quantity);
            if (quantity.IsFailure)
            {
                return Result.Failure<IReadOnlyCollection<Ticket>>(OrderErrors.InvalidQuantity);
            }

            for (int i = 0; i < quantity.Value.Count; i++)
            {
                tickets.Add(Ticket.Create(this, ticketType, utcNow));
            }
        }

        if (tickets.Count > 0)
        {
            TicketsIssued = true;
            Raise(new OrderTicketsIssuedDomainEvent(Id));
        }

        return tickets;
    }

    private Result Transition(OrderStatus expected, OrderStatus next)
    {
        if (Status != expected)
        {
            return Result.Failure(OrderErrors.InvalidStatus);
        }

        Status = next;
        return Result.Success();
    }
}
