using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Orders;

public static class OrderErrors
{
    public static Error NotFound(Guid orderId) =>
        Error.NotFound("Orders.NotFound", $"The order with the identifier {orderId} was not found");


    public static readonly Error TicketsAlreadyIssues = Error.Problem(
        "Order.TicketsAlreadyIssued",
        "The tickets for this order were already issued");

    public static readonly Error CurrencyMismatch = Error.Problem(
        "Order.CurrencyMismatch",
        "All items in an order must use the same currency");

    public static readonly Error InvalidQuantity = Error.Problem(
        "Order.InvalidQuantity",
        "Order item quantity must be a positive whole number");
}
