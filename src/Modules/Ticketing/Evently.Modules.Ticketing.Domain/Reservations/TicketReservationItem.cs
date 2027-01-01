namespace Evently.Modules.Ticketing.Domain.Reservations;

public sealed class TicketReservationItem
{
    private TicketReservationItem()
    {
    }

    public Guid Id { get; private set; }

    public Guid ReservationId { get; private set; }

    public Guid EventId { get; private set; }

    public Guid TicketTypeId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Price { get; private set; }

    public string Currency { get; private set; }

    internal static TicketReservationItem Create(
        Guid reservationId,
        Guid eventId,
        Guid ticketTypeId,
        TicketQuantity quantity,
        Money unitPrice,
        Money lineTotal)
    {
        return new TicketReservationItem
        {
            Id = Guid.NewGuid(),
            ReservationId = reservationId,
            EventId = eventId,
            TicketTypeId = ticketTypeId,
            Quantity = quantity.Count,
            UnitPrice = unitPrice.Amount,
            Price = lineTotal.Amount,
            Currency = unitPrice.Currency
        };
    }
}
