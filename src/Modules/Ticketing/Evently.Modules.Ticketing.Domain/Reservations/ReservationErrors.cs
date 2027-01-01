using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Reservations;

public static class ReservationErrors
{
    public static Error NotFound(Guid reservationId) =>
        Error.NotFound(
            "Reservations.NotFound",
            $"The reservation with identifier {reservationId} was not found.");

    public static Error Expired(Guid reservationId) =>
        Error.Conflict(
            "Reservations.Expired",
            $"The reservation {reservationId} has expired and its inventory has been released.");

    public static readonly Error InvalidStatus = Error.Conflict(
        "Reservations.InvalidStatus",
        "The current reservation status does not allow this operation.");

    public static readonly Error Empty = Error.Problem(
        "Reservations.Empty",
        "At least one item is required to create or confirm a reservation.");

    public static readonly Error CurrencyMismatch = Error.Problem(
        "Reservations.CurrencyMismatch",
        "All items in a reservation must use the same currency.");

    public static readonly Error InvalidExpiration = Error.Problem(
        "Reservations.InvalidExpiration",
        "Reservation expiration must be in the future.");
}
