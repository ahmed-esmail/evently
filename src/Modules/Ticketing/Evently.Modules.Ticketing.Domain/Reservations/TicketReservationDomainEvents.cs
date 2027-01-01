using Evently.Common.Domain;

namespace Evently.Modules.Ticketing.Domain.Reservations;

public sealed class TicketReservationCreatedDomainEvent(Guid reservationId, DateTime expiresAtUtc) : DomainEvent
{
    public Guid ReservationId { get; init; } = reservationId;

    public DateTime ExpiresAtUtc { get; init; } = expiresAtUtc;
}

public sealed class TicketReservationConfirmedDomainEvent(Guid reservationId, Guid orderId) : DomainEvent
{
    public Guid ReservationId { get; init; } = reservationId;

    public Guid OrderId { get; init; } = orderId;
}

public sealed class TicketReservationExpiredDomainEvent(Guid reservationId) : DomainEvent
{
    public Guid ReservationId { get; init; } = reservationId;
}

public sealed class TicketReservationReleasedDomainEvent(Guid reservationId) : DomainEvent
{
    public Guid ReservationId { get; init; } = reservationId;
}

public sealed class TicketReservationFailedDomainEvent(Guid reservationId, string reason) : DomainEvent
{
    public Guid ReservationId { get; init; } = reservationId;

    public string Reason { get; init; } = reason;
}
