using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Reservations.CreateReservation;

public sealed record CreateReservationCommand(
    Guid CustomerId,
    Guid? IdempotencyKey = null,
    bool ClearCart = true) : ICommand<ReservationResponse>;
