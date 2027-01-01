using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Domain.Reservations;

public sealed class TicketReservation : Entity
{
    private readonly List<TicketReservationItem> _items = [];

    private TicketReservation()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid? OrderId { get; private set; }

    public Guid? IdempotencyKey { get; private set; }

    public ReservationStatus Status { get; private set; }

    public decimal TotalPrice { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime ExpiresAtUtc { get; private set; }

    public DateTime? ConfirmedAtUtc { get; private set; }

    public DateTime? ReleasedAtUtc { get; private set; }

    public Guid? PaymentTransactionId { get; private set; }

    public string? FailureReason { get; private set; }

    public IReadOnlyCollection<TicketReservationItem> Items => _items.ToList();

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAtUtc;

    public static Result<TicketReservation> Create(
        Customer customer,
        DateTime utcNow,
        DateTime expiresAtUtc,
        Guid? idempotencyKey = null)
    {
        if (expiresAtUtc <= utcNow)
        {
            return Result.Failure<TicketReservation>(ReservationErrors.InvalidExpiration);
        }

        var reservation = new TicketReservation
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            IdempotencyKey = idempotencyKey is { } key && key != Guid.Empty ? key : null,
            Status = ReservationStatus.Active,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = expiresAtUtc
        };

        reservation.Raise(new TicketReservationCreatedDomainEvent(reservation.Id, reservation.ExpiresAtUtc));

        return reservation;
    }

    public Result AddItem(TicketType ticketType, TicketQuantity quantity)
    {
        if (Status != ReservationStatus.Active)
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        Result<Money> price = Money.Create(ticketType.Price, ticketType.Currency);
        if (price.IsFailure)
        {
            return Result.Failure(price.Error);
        }

        Money unitPrice = price.Value;
        if (_items.Count > 0 && Currency != unitPrice.Currency)
        {
            return Result.Failure(ReservationErrors.CurrencyMismatch);
        }

        Result<Money> lineTotal = unitPrice.Multiply(quantity);
        if (lineTotal.IsFailure)
        {
            return Result.Failure(lineTotal.Error);
        }

        if (TotalPrice > decimal.MaxValue - lineTotal.Value.Amount)
        {
            return Result.Failure(Error.Problem("Money.Overflow", "The total amount is too large."));
        }

        _items.Add(TicketReservationItem.Create(
            Id,
            ticketType.EventId,
            ticketType.Id,
            quantity,
            unitPrice,
            lineTotal.Value));

        TotalPrice += lineTotal.Value.Amount;
        Currency = unitPrice.Currency;

        return Result.Success();
    }

    public Result<Money> BeginPayment(DateTime utcNow)
    {
        if (Status != ReservationStatus.Active)
        {
            return Result.Failure<Money>(ReservationErrors.InvalidStatus);
        }

        if (IsExpired(utcNow))
        {
            return Result.Failure<Money>(ReservationErrors.Expired(Id));
        }

        if (_items.Count == 0)
        {
            return Result.Failure<Money>(ReservationErrors.Empty);
        }

        Result<Money> total = Money.Create(TotalPrice, Currency);
        if (total.IsSuccess)
        {
            Status = ReservationStatus.PaymentPending;
        }

        return total;
    }

    public Result RecordExternalPayment(PaymentTransactionId transactionId)
    {
        if (Status != ReservationStatus.PaymentPending)
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        if (transactionId.Value == Guid.Empty)
        {
            return Result.Failure(PaymentErrors.MissingTransaction);
        }

        PaymentTransactionId = transactionId.Value;
        return Result.Success();
    }

    public Result Confirm(Guid orderId, DateTime utcNow)
    {
        if (Status != ReservationStatus.PaymentPending)
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        if (orderId == Guid.Empty)
        {
            return Result.Failure(Error.Problem("Reservations.InvalidOrder", "Order identifier must be non-empty."));
        }

        OrderId = orderId;
        ConfirmedAtUtc = utcNow;
        Status = ReservationStatus.Confirmed;

        Raise(new TicketReservationConfirmedDomainEvent(Id, orderId));

        return Result.Success();
    }

    public Result MarkPaymentFailed(string reason, DateTime utcNow)
    {
        if (Status != ReservationStatus.PaymentPending)
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        FailureReason = string.IsNullOrWhiteSpace(reason) ? "Payment failed." : reason.Trim();
        ReleasedAtUtc = utcNow;
        Status = ReservationStatus.Failed;

        Raise(new TicketReservationFailedDomainEvent(Id, FailureReason));

        return Result.Success();
    }

    public Result Expire(DateTime utcNow)
    {
        if (Status is not (ReservationStatus.Active or ReservationStatus.PaymentPending))
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        if (!IsExpired(utcNow))
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        ReleasedAtUtc = utcNow;
        Status = ReservationStatus.Expired;

        Raise(new TicketReservationExpiredDomainEvent(Id));

        return Result.Success();
    }

    public Result Release(DateTime utcNow)
    {
        if (Status != ReservationStatus.Active)
        {
            return Result.Failure(ReservationErrors.InvalidStatus);
        }

        ReleasedAtUtc = utcNow;
        Status = ReservationStatus.Released;

        Raise(new TicketReservationReleasedDomainEvent(Id));

        return Result.Success();
    }
}
