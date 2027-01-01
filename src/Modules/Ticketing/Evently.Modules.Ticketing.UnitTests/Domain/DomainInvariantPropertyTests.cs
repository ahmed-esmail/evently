using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Reservations;
using FsCheck;
using FsCheck.Xunit;

namespace Evently.Modules.Ticketing.UnitTests.Domain;

public sealed class DomainInvariantPropertyTests
{
    [Property(MaxTest = 200)]
    public bool Money_ShouldAcceptOnlyNonNegativeAmountsWithThreeLetterCurrency(int cents, bool negative)
    {
        decimal amount = Math.Abs((decimal)cents) / 100m * (negative && cents != 0 ? -1m : 1m);
        Result<Money> result = Money.Create(amount, "usd");

        if (amount < 0m)
        {
            return result.IsFailure;
        }

        return result.IsSuccess &&
               result.Value.Amount == amount &&
               result.Value.Currency == "USD";
    }

    [Property(MaxTest = 200)]
    public bool TicketQuantity_ShouldAcceptOnlyPositiveWholeNumbers(int rawCount)
    {
        Result<TicketQuantity> result = TicketQuantity.Create(rawCount);

        return rawCount > 0
            ? result.IsSuccess && result.Value.Count == rawCount
            : result.IsFailure;
    }

    [Property(MaxTest = 200)]
    public bool TicketQuantity_ShouldRejectFractionalValues(PositiveInt wholePart)
    {
        decimal fractional = wholePart.Get + 0.5m;
        return TicketQuantity.Create(fractional).IsFailure;
    }

    [Property(MaxTest = 200)]
    public bool TicketType_InventoryConservation_HoldsUnderArbitraryReserveAndReleaseSequences(
        PositiveInt capacityInput,
        int[] operations)
    {
        int capacity = Math.Clamp(capacityInput.Get, 1, 500);
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", 25m, "USD", capacity).Value;

        foreach (int op in operations)
        {
            int magnitude = Math.Clamp(Math.Abs(op % 20) + 1, 1, 20);
            TicketQuantity qty = TicketQuantity.Create(magnitude).Value;

            if (op >= 0)
            {
                decimal before = ticketType.AvailableQuantity;
                Evently.Common.Domain.Result reserve = ticketType.UpdateQuantity(qty);
                if (before >= magnitude)
                {
                    if (reserve.IsFailure || ticketType.AvailableQuantity != before - magnitude)
                    {
                        return false;
                    }
                }
                else if (reserve.IsSuccess || ticketType.AvailableQuantity != before)
                {
                    return false;
                }
            }
            else
            {
                ticketType.Release(qty);
            }

            if (ticketType.AvailableQuantity < 0m || ticketType.AvailableQuantity > ticketType.Quantity)
            {
                return false;
            }
        }

        return true;
    }

    [Property(MaxTest = 100)]
    public bool TicketReservation_NeverTransitionsOutOfTerminalState(int[] actionCodes)
    {
        DateTime now = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
        var customer = Customer.Create(Guid.NewGuid(), "prop@example.com", "Test", "User");
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", 50m, "USD", 100m).Value;
        TicketReservation reservation = TicketReservation.Create(customer, now, now.AddMinutes(10)).Value;
        reservation.AddItem(ticketType, TicketQuantity.Create(1m).Value);

        ReservationStatus? terminalState = null;

        foreach (int rawAction in actionCodes)
        {
            int action = Math.Abs(rawAction) % 6;
            _ = action switch
            {
                0 => reservation.BeginPayment(now.AddMinutes(1)).IsSuccess,
                1 => reservation.Confirm(Guid.NewGuid(), now.AddMinutes(2)).IsSuccess,
                2 => reservation.MarkPaymentFailed("declined", now.AddMinutes(2)).IsSuccess,
                3 => reservation.Expire(now.AddMinutes(15)).IsSuccess,
                4 => reservation.Release(now.AddMinutes(1)).IsSuccess,
                _ => reservation.AddItem(ticketType, TicketQuantity.Create(1m).Value).IsSuccess
            };

            if (terminalState.HasValue && reservation.Status != terminalState.Value)
            {
                return false;
            }

            if (reservation.Status is ReservationStatus.Confirmed
                or ReservationStatus.Expired
                or ReservationStatus.Released
                or ReservationStatus.Failed)
            {
                terminalState = reservation.Status;
            }
        }

        return true;
    }
}
