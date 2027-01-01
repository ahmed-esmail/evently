using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Reservations;

public sealed class TicketReservationTests : BaseTest
{
    private static readonly DateTime Now = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_ShouldFail_WhenExpirationIsNotInFuture()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), "Ada", "Lovelace");

        Result<TicketReservation> result = TicketReservation.Create(customer, Now, Now);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ReservationErrors.InvalidExpiration);
    }

    [Fact]
    public void ReservationLifecycle_ShouldSupportActiveToPaymentPendingToConfirmed()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), "Ada", "Lovelace");
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 75m, "USD", 10m).Value;

        TicketReservation reservation = TicketReservation.Create(customer, Now, Now.AddMinutes(10)).Value;
        reservation.AddItem(ticketType, TicketQuantity.Create(2m).Value).IsSuccess.Should().BeTrue();

        Result<Money> begin = reservation.BeginPayment(Now.AddMinutes(1));
        begin.IsSuccess.Should().BeTrue();
        begin.Value.Should().Be(Money.Create(150m, "USD").Value);
        reservation.Status.Should().Be(ReservationStatus.PaymentPending);

        var txId = new PaymentTransactionId(Guid.NewGuid());
        reservation.RecordExternalPayment(txId).IsSuccess.Should().BeTrue();

        var orderId = Guid.NewGuid();
        Result confirm = reservation.Confirm(orderId, Now.AddMinutes(2));
        confirm.IsSuccess.Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        reservation.OrderId.Should().Be(orderId);
        reservation.PaymentTransactionId.Should().Be(txId.Value);
    }

    [Fact]
    public void BeginPayment_ShouldFail_WhenReservationExpired()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), "Ada", "Lovelace");
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", 50m, "USD", 10m).Value;

        TicketReservation reservation = TicketReservation.Create(customer, Now, Now.AddMinutes(5)).Value;
        reservation.AddItem(ticketType, TicketQuantity.Create(1m).Value).IsSuccess.Should().BeTrue();

        Result<Money> begin = reservation.BeginPayment(Now.AddMinutes(5));

        begin.IsFailure.Should().BeTrue();
        begin.Error.Should().Be(ReservationErrors.Expired(reservation.Id));
        reservation.Status.Should().Be(ReservationStatus.Active);
    }

    [Fact]
    public void Expire_ShouldFailBeforeExpiration_AndSucceedAtOrAfterExpiration()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), "Ada", "Lovelace");
        TicketReservation reservation = TicketReservation.Create(customer, Now, Now.AddMinutes(10)).Value;

        reservation.Expire(Now.AddMinutes(9)).IsFailure.Should().BeTrue();

        Result expired = reservation.Expire(Now.AddMinutes(10));
        expired.IsSuccess.Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Expired);
        reservation.ReleasedAtUtc.Should().Be(Now.AddMinutes(10));
    }

    [Fact]
    public void TicketTypeRelease_ShouldRestoreQuantityWithoutExceedingOriginalCapacity()
    {
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "GA", 50m, "USD", 10m).Value;

        ticketType.UpdateQuantity(TicketQuantity.Create(4m).Value).IsSuccess.Should().BeTrue();
        ticketType.AvailableQuantity.Should().Be(6m);

        ticketType.Release(TicketQuantity.Create(4m).Value).IsSuccess.Should().BeTrue();
        ticketType.AvailableQuantity.Should().Be(10m);

        ticketType.Release(TicketQuantity.Create(5m).Value).IsSuccess.Should().BeTrue();
        ticketType.AvailableQuantity.Should().Be(10m);
    }
}
