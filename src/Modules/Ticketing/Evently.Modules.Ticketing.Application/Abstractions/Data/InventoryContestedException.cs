namespace Evently.Modules.Ticketing.Application.Abstractions.Data;

public sealed class InventoryContestedException : Exception
{
    public InventoryContestedException(Guid ticketTypeId, Exception? innerException = null)
        : base($"Inventory lock for ticket type {ticketTypeId} is currently contested.", innerException)
    {
        TicketTypeId = ticketTypeId;
    }

    public Guid TicketTypeId { get; }
}
