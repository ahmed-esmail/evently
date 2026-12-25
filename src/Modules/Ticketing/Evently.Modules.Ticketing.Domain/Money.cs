using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain;

public sealed record Money
{
    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static Result<Money> Create(decimal amount, string currency)
    {
        if (amount < 0 || string.IsNullOrWhiteSpace(currency))
        {
            return Result.Failure<Money>(Error.Problem(
                "Money.Invalid", "An amount must be non-negative and have a currency."));
        }

        return new Money(amount, currency.Trim().ToUpperInvariant());
    }

    public Result<Money> Multiply(TicketQuantity quantity)
    {
        try
        {
            return new Money(Amount * quantity.Count, Currency);
        }
        catch (OverflowException)
        {
            return Result.Failure<Money>(Error.Problem("Money.Overflow", "The total amount is too large."));
        }
    }
}
