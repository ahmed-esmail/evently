using Evently.Modules.Ticketing.Domain;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Orders;

public sealed class PricingTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(0.01)]
    [InlineData(2147483648L)]
    public void Quantity_ShouldRejectInvalidTicketCounts(decimal count)
    {
        TicketQuantity.Create(count).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Quantity_ShouldAcceptLargestRepresentableTicketCount()
    {
        TicketQuantity.Create(int.MaxValue).Value.Count.Should().Be(int.MaxValue);
    }

    [Fact]
    public void Money_ShouldNormalizeCurrencyAndCalculateLineTotals()
    {
        Money price = Money.Create(12.50m, " usd ").Value;
        price.Should().Be(Money.Create(12.5m, "USD").Value);
        price.Multiply(TicketQuantity.Create(3).Value).Value.Should().Be(Money.Create(37.5m, "USD").Value);
    }

    [Fact]
    public void Money_ShouldRejectInvalidPricesAndOverflow()
    {
        Money.Create(-1m, "USD").IsFailure.Should().BeTrue();
        Money.Create(1m, "  ").IsFailure.Should().BeTrue();
        Money price = Money.Create(decimal.MaxValue, "USD").Value;
        price.Multiply(TicketQuantity.Create(2).Value).IsFailure.Should().BeTrue();
    }
}
