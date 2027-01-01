using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Reservations.GetReservation;

public sealed record GetReservationQuery(Guid ReservationId, Guid CustomerId) : IQuery<ReservationResponse>;
