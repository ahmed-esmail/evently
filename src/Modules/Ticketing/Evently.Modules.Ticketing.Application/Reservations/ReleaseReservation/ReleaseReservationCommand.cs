using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Reservations.ReleaseReservation;

public sealed record ReleaseReservationCommand(Guid ReservationId, Guid CustomerId) : ICommand;
