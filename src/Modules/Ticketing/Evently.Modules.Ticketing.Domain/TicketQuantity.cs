using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain;

public sealed record TicketQuantity
{
    private TicketQuantity(int value) => Count = value;

    public int Count { get; }

    public static Result<TicketQuantity> Create(decimal value)
    {
        if (value is <= 0 or > int.MaxValue || decimal.Truncate(value) != value)
        {
            return Result.Failure<TicketQuantity>(Error.Problem(
                "Tickets.InvalidQuantity", "Ticket quantity must be a positive whole number within the supported range."));
        }

        return new TicketQuantity((int)value);
    }
}
