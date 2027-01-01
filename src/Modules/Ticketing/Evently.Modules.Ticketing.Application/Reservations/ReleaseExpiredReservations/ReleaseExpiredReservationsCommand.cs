using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Reservations.ReleaseExpiredReservations;

public sealed record ReleaseExpiredReservationsCommand(int BatchSize = 100) : ICommand<int>;
