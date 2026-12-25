using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Payments;

public static class PaymentErrors
{
    public static Error NotFound(Guid paymentId) =>
        Error.NotFound("Payments.NotFound", $"The payment with the identifier {paymentId} was not found");

    public static readonly Error MissingTransaction =
        Error.Problem("Payments.MissingTransaction", "The payment response has no transaction identifier.");

    public static readonly Error AlreadyRefunded =
        Error.Problem("Payments.AlreadyRefunded", "The payment was already refunded");

    public static readonly Error NotEnoughFunds =
        Error.Problem("Payments.NotEnoughFunds", "There are not enough funds for a refund");

    public static readonly Error InvalidRefundAmount =
        Error.Problem("Payments.InvalidRefundAmount", "The refund amount must be greater than zero");
}
