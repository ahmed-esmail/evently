namespace Evently.Modules.Ticketing.Domain.Payments;

public sealed class PaymentEventRefund
{
    private PaymentEventRefund()
    {
    }

    public Guid PaymentId { get; private set; }

    public Guid EventId { get; private set; }

    public decimal Amount { get; private set; }

    public DateTime RefundedAtUtc { get; private set; }

    internal static PaymentEventRefund Create(
        Guid paymentId,
        Guid eventId,
        decimal amount,
        DateTime refundedAtUtc)
    {
        return new PaymentEventRefund
        {
            PaymentId = paymentId,
            EventId = eventId,
            Amount = amount,
            RefundedAtUtc = refundedAtUtc
        };
    }
}
