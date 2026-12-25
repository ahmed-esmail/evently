using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Payments;

public class PaymentTests : BaseTest
{
    [Fact]
    public void Create_ShouldRaiseDomainEvent_WhenPaymentIsCreated()
    {
        //Arrange
        var customer = Customer.Create(
            Guid.NewGuid(),
            Faker.Internet.Email(),
            Faker.Name.FirstName(),
            Faker.Name.LastName());

        var order = Order.Create(customer, DateTime.UnixEpoch);

        //Act
        Result<Payment> result = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);

        //Assert
        PaymentCreatedDomainEvent domainEvent =
            AssertDomainEventWasPublished<PaymentCreatedDomainEvent>(result.Value);

        domainEvent.PaymentId.Should().Be(result.Value.Id);
    }

    [Fact]
    public void Refund_ShouldReturnFailure_WhenAlreadyRefunded()
    {
        //Arrange
        decimal amount = 100m;

        var customer = Customer.Create(
            Guid.NewGuid(),
            Faker.Internet.Email(),
            Faker.Name.FirstName(),
            Faker.Name.LastName());

        var order = Order.Create(customer, DateTime.UnixEpoch);

        Result<Payment> paymentResult = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(amount, "USD").Value, DateTime.UnixEpoch);

        Payment payment = paymentResult.Value;

        payment.Refund(amount, DateTime.UnixEpoch);

        //Act
        Result result = payment.Refund(amount, DateTime.UnixEpoch);

        //Assert
        result.Error.Should().Be(PaymentErrors.AlreadyRefunded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Refund_ShouldReturnFailure_WhenAmountIsNotPositive(decimal invalidAmount)
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);

        Result result = payment.Refund(invalidAmount, DateTime.UnixEpoch);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(PaymentErrors.InvalidRefundAmount);
        payment.RefundedAtUtc.Should().BeNull();
    }

    [Fact]
    public void Refund_ShouldSetRefundedAtUtc_WhenValidRefundProcessed()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);

        Result result = payment.Refund(40m, DateTime.UnixEpoch);

        result.IsSuccess.Should().BeTrue();
        payment.AmountRefunded.Should().Be(40m);
        payment.RefundedAtUtc.Should().Be(DateTime.UnixEpoch);
    }

    [Fact]
    public void RefundForEvent_ShouldRefundOnlyCanceledEventAmount_WhenOrderHasMultipleEvents()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);
        var canceledEventId = Guid.NewGuid();

        Result<decimal> result = payment.RefundForEvent(canceledEventId, 100m, DateTime.UnixEpoch);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(100m);
        payment.AmountRefunded.Should().Be(100m);
        payment.RemainingAmount.Should().Be(200m);
        payment.HasEventRefund(canceledEventId).Should().BeTrue();
        payment.EventRefunds.Should().ContainSingle(r =>
            r.PaymentId == payment.Id &&
            r.EventId == canceledEventId &&
            r.Amount == 100m);

        PaymentPartiallyRefundedDomainEvent domainEvent =
            AssertDomainEventWasPublished<PaymentPartiallyRefundedDomainEvent>(payment);
        domainEvent.RefundAmount.Should().Be(100m);
    }

    [Fact]
    public void RefundForEvent_ShouldBeIdempotent_WhenRepeatedForSameEvent()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);
        var canceledEventId = Guid.NewGuid();

        Result<decimal> first = payment.RefundForEvent(canceledEventId, 100m, DateTime.UnixEpoch);
        payment.ClearDomainEvents();

        Result<decimal> second = payment.RefundForEvent(canceledEventId, 100m, DateTime.UnixEpoch);

        first.IsSuccess.Should().BeTrue();
        first.Value.Should().Be(100m);
        second.IsSuccess.Should().BeTrue();
        second.Value.Should().Be(decimal.Zero);
        payment.AmountRefunded.Should().Be(100m);
        payment.RemainingAmount.Should().Be(200m);
        payment.EventRefunds.Should().HaveCount(1);
        payment.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void RefundForEvent_ShouldCapByRemainingBalance_WhenExistingPartialRefundExists()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);
        var eventId = Guid.NewGuid();

        payment.Refund(250m, DateTime.UnixEpoch);
        payment.ClearDomainEvents();

        Result<decimal> result = payment.RefundForEvent(eventId, 100m, DateTime.UnixEpoch);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(50m);
        payment.AmountRefunded.Should().Be(300m);
        payment.RemainingAmount.Should().Be(decimal.Zero);
        payment.EventRefunds.Should().ContainSingle(r => r.EventId == eventId && r.Amount == 50m);

        PaymentRefundedDomainEvent domainEvent = AssertDomainEventWasPublished<PaymentRefundedDomainEvent>(payment);
        domainEvent.RefundAmount.Should().Be(50m);
    }

    [Fact]
    public void RefundForEvent_ShouldReturnZero_WhenPaymentIsAlreadyFullyRefunded()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);
        var eventId = Guid.NewGuid();

        payment.Refund(100m, DateTime.UnixEpoch);
        payment.ClearDomainEvents();

        Result<decimal> result = payment.RefundForEvent(eventId, 100m, DateTime.UnixEpoch);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(decimal.Zero);
        payment.AmountRefunded.Should().Be(100m);
        payment.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void RefundForEvent_ShouldRefundEachEventSeparately_WhenBothEventsAreCanceled()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(300m, "USD").Value, DateTime.UnixEpoch);
        var firstEventId = Guid.NewGuid();
        var secondEventId = Guid.NewGuid();

        Result<decimal> first = payment.RefundForEvent(firstEventId, 100m, DateTime.UnixEpoch);
        Result<decimal> second = payment.RefundForEvent(secondEventId, 200m, DateTime.UnixEpoch);

        first.IsSuccess.Should().BeTrue();
        first.Value.Should().Be(100m);
        second.IsSuccess.Should().BeTrue();
        second.Value.Should().Be(200m);
        payment.AmountRefunded.Should().Be(300m);
        payment.RemainingAmount.Should().Be(decimal.Zero);
        payment.EventRefunds.Should().HaveCount(2);
        AssertDomainEventWasPublished<PaymentPartiallyRefundedDomainEvent>(payment).RefundAmount.Should().Be(100m);
        AssertDomainEventWasPublished<PaymentRefundedDomainEvent>(payment).RefundAmount.Should().Be(200m);
    }

    [Fact]
    public void Refund_ShouldTreatNullAmountRefundedAsZero_WhenLegacyRowHasNullAmountRefunded()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), Faker.Name.FirstName(), Faker.Name.LastName());
        var order = Order.Create(customer, DateTime.UnixEpoch);
        var payment = Payment.Create(order, new PaymentTransactionId(Guid.NewGuid()), Money.Create(100m, "USD").Value, DateTime.UnixEpoch);

        typeof(Payment)
            .GetProperty(nameof(Payment.AmountRefunded))!
            .SetValue(payment, null);

        Result<decimal> result = payment.RefundForEvent(Guid.NewGuid(), 60m, DateTime.UnixEpoch);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(60m);
        payment.AmountRefunded.Should().Be(60m);
        payment.RemainingAmount.Should().Be(40m);
    }
}
