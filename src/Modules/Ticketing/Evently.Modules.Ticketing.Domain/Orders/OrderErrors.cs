using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Orders;

public static class OrderErrors
{
    public static Error NotFound(Guid orderId) =>
        Error.NotFound("Orders.NotFound", $"The order with the identifier {orderId} was not found");

    public static readonly Error InvalidStatus = Error.Conflict(
        "Order.InvalidStatus", "The current order status does not allow this operation.");

    public static readonly Error Empty = Error.Problem(
        "Order.Empty", "Add an item before starting payment.");

    public static readonly Error PaymentMismatch = Error.Problem(
        "Order.PaymentMismatch", "The charged amount and currency must match the order total.");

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
