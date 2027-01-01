using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;

public sealed record ConfirmReservationCommand(Guid ReservationId, Guid CustomerId) : ICommand<Guid>;
