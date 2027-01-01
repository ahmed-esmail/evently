using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Events;

public sealed class TicketType : Entity
{
    private TicketType()
    {
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }

    public string Name { get; private set; }

    public decimal Price { get; private set; }

    public string Currency { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal AvailableQuantity { get; private set; }

    public static Result<TicketType> Create(
        Guid id,
        Guid eventId,
        string name,
        decimal price,
        string currency,
        decimal quantity)
    {
        Result<Money> unitPrice = Money.Create(price, currency);
        if (unitPrice.IsFailure)
        {
            return Result.Failure<TicketType>(unitPrice.Error);
        }

        Result<TicketQuantity> capacity = TicketQuantity.Create(quantity);
        if (capacity.IsFailure)
        {
            return Result.Failure<TicketType>(capacity.Error);
        }

        var ticketType = new TicketType
        {
            Id = id,
            EventId = eventId,
            Name = name,
            Price = unitPrice.Value.Amount,
            Currency = unitPrice.Value.Currency,
            Quantity = capacity.Value.Count,
            AvailableQuantity = capacity.Value.Count
        };

        return ticketType;
    }

    public Result UpdatePrice(decimal price)
    {
        Result<Money> unitPrice = Money.Create(price, Currency);
        if (unitPrice.IsFailure)
        {
            return Result.Failure(unitPrice.Error);
        }

        Price = unitPrice.Value.Amount;

        return Result.Success();
    }

    public Result UpdateQuantity(TicketQuantity quantity)
    {
        if (AvailableQuantity < quantity.Count)
        {
            return Result.Failure(TicketTypeErrors.NotEnoughQuantity(AvailableQuantity));
        }

        AvailableQuantity -= quantity.Count;

        if (AvailableQuantity == 0)
        {
            Raise(new TicketTypeSoldOutDomainEvent(Id));
        }

        return Result.Success();
    }

    public Result Release(TicketQuantity quantity)
    {
        AvailableQuantity = Math.Min(Quantity, AvailableQuantity + quantity.Count);
        return Result.Success();
    }
}
