namespace Evently.Modules.Ticketing.Domain.Reservations;

public enum ReservationStatus
{
    Active = 0,
    PaymentPending = 1,
    Confirmed = 2,
    Expired = 3,
    Released = 4,
    Failed = 5
}
