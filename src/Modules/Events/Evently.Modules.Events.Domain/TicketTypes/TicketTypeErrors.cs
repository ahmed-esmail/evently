using Evently.Common.Domain;

namespace Evently.Modules.Events.Domain.TicketTypes;

public static class TicketTypeErrors
{
    public static readonly Error InvalidPrice = Error.Problem(
        "TicketTypes.InvalidPrice", "Ticket prices must be positive and have a currency.");

    public static readonly Error InvalidCapacity = Error.Problem(
        "TicketTypes.InvalidCapacity", "Ticket capacity must be a positive whole number within the supported range.");

    public static Error NotFound(Guid ticketTypeId) =>
        Error.NotFound("TicketTypes.NotFound", $"The ticket type with the identifier {ticketTypeId} was not found");
}
