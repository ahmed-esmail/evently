using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Orders;

namespace Evently.Modules.Ticketing.Domain.Payments;

public sealed class Payment : Entity
{
    private readonly List<PaymentEventRefund> _eventRefunds = [];

    private Payment()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid TransactionId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public decimal? AmountRefunded { get; private set; } = decimal.Zero;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? RefundedAtUtc { get; private set; }

    public IReadOnlyCollection<PaymentEventRefund> EventRefunds => _eventRefunds.ToList();

    public decimal RemainingAmount => Math.Max(decimal.Zero, Amount - (AmountRefunded ?? decimal.Zero));

    public static Payment Create(Order order, PaymentTransactionId transactionId, Money amount, DateTime utcNow)
    {
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            TransactionId = transactionId.Value,
            Amount = amount.Amount,
            Currency = amount.Currency,
            CreatedAtUtc = utcNow
        };

        payment.Raise(new PaymentCreatedDomainEvent(payment.Id));

        return payment;
    }

    public bool HasEventRefund(Guid eventId) => _eventRefunds.Any(r => r.EventId == eventId);

    public decimal GetRefundedAmountForEvent(Guid eventId) =>
        _eventRefunds.Where(r => r.EventId == eventId).Sum(r => r.Amount);

    public Result Refund(decimal refundAmount, DateTime utcNow)
    {
        if (refundAmount <= decimal.Zero)
        {
            return Result.Failure(PaymentErrors.InvalidRefundAmount);
        }

        decimal alreadyRefunded = AmountRefunded ?? decimal.Zero;

        if (alreadyRefunded >= Amount)
        {
            return Result.Failure(PaymentErrors.AlreadyRefunded);
        }

        if (refundAmount > RemainingAmount)
        {
            return Result.Failure(PaymentErrors.NotEnoughFunds);
        }

        AmountRefunded = alreadyRefunded + refundAmount;
        RefundedAtUtc = utcNow;

        if (Amount == AmountRefunded)
        {
            Raise(new PaymentRefundedDomainEvent(Id, TransactionId, refundAmount));
        }
        else
        {
            Raise(new PaymentPartiallyRefundedDomainEvent(Id, TransactionId, refundAmount));
        }

        return Result.Success();
    }

    public Result<decimal> RefundForEvent(Guid eventId, decimal eventAmount, DateTime utcNow)
    {
        if (eventAmount <= decimal.Zero || HasEventRefund(eventId))
        {
            return Result.Success(decimal.Zero);
        }

        decimal remainingAmount = RemainingAmount;

        if (remainingAmount <= decimal.Zero)
        {
            return Result.Success(decimal.Zero);
        }

        decimal refundAmount = Math.Min(eventAmount, remainingAmount);

        Result refundResult = Refund(refundAmount, utcNow);

        if (refundResult.IsFailure)
        {
            return Result.Failure<decimal>(refundResult.Error);
        }

        _eventRefunds.Add(PaymentEventRefund.Create(Id, eventId, refundAmount, RefundedAtUtc!.Value));

        return Result.Success(refundAmount);
    }
}
