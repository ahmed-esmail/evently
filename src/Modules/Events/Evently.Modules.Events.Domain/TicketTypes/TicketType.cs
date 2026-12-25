using Evently.Common.Domain;
using Evently.Modules.Events.Domain.Events;

namespace Evently.Modules.Events.Domain.TicketTypes;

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

    public static Result<TicketType> Create(
        Event @event,
        string name,
        decimal price,
        string currency,
        decimal quantity)
    {
        if (price <= 0 || string.IsNullOrWhiteSpace(currency))
        {
            return Result.Failure<TicketType>(TicketTypeErrors.InvalidPrice);
        }

        if (!IsValidCapacity(quantity))
        {
            return Result.Failure<TicketType>(TicketTypeErrors.InvalidCapacity);
        }

        var ticketType = new TicketType
        {
            Id = Guid.NewGuid(),
            EventId = @event.Id,
            Name = name,
            Price = price,
            Currency = currency.Trim().ToUpperInvariant(),
            Quantity = quantity
        };

        return ticketType;
    }

    public static bool IsValidCapacity(decimal quantity) =>
        quantity is > 0 and <= int.MaxValue && decimal.Truncate(quantity) == quantity;

    public Result UpdatePrice(decimal price)
    {
        if (price <= 0)
        {
            return Result.Failure(TicketTypeErrors.InvalidPrice);
        }

        if (Price == price)
        {
            return Result.Success();
        }

        Price = price;

        Raise(new TicketTypePriceChangedDomainEvent(Id, Price));

        return Result.Success();
    }
}
