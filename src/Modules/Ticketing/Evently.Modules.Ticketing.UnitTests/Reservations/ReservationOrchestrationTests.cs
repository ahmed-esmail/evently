using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;
using Evently.Modules.Ticketing.Application.Reservations.ReleaseExpiredReservations;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Evently.Modules.Ticketing.UnitTests.Reservations;

public sealed class ReservationOrchestrationTests : BaseTest
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    private readonly ICustomerRepository _customerRepository = Substitute.For<ICustomerRepository>();
    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly ITicketTypeRepository _ticketTypeRepository = Substitute.For<ITicketTypeRepository>();
    private readonly ITicketReservationRepository _reservationRepository = Substitute.For<ITicketReservationRepository>();
    private readonly IOrderRepository _orderRepository = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _paymentRepository = Substitute.For<IPaymentRepository>();
    private readonly IPaymentReconciliationRepository _reconciliationRepository = Substitute.For<IPaymentReconciliationRepository>();
    private readonly IPaymentService _paymentService = Substitute.For<IPaymentService>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();

    public ReservationOrchestrationTests()
    {
        _clock.UtcNow.Returns(Now);
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
    }

    [Fact]
    public async Task ConfirmReservation_ShouldReleaseInventory_WhenPaymentTimesOut()
    {
        (Customer customer, Event activeEvent, TicketType ticketType, TicketReservation reservation) = CreateActiveReservation();

        _reservationRepository.GetWithLockAsync(reservation.Id, Arg.Any<CancellationToken>()).Returns(reservation);
        _eventRepository.GetForTicketTypesWithShareLockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([activeEvent]);
        _ticketTypeRepository.GetByIdsWithLockAsync(Arg.Any<Guid[]>(), false, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType> { [ticketType.Id] = ticketType });
        _paymentService.ChargeAsync(Arg.Any<Money>()).ThrowsAsync(new TimeoutException("Gateway timed out"));

        ConfirmReservationCommandHandler handler = CreateConfirmHandler();
        Result<Guid> result = await handler.Handle(new ConfirmReservationCommand(reservation.Id, customer.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(PaymentErrors.TimedOut);
        reservation.Status.Should().Be(ReservationStatus.Failed);
        ticketType.AvailableQuantity.Should().Be(10m);
        _orderRepository.DidNotReceive().Insert(Arg.Any<Order>());
    }

    [Fact]
    public async Task ConfirmReservation_ShouldCompensateAndReconcile_WhenLocalPersistenceFailsAfterPaymentSucceeded()
    {
        (Customer customer, Event activeEvent, TicketType ticketType, TicketReservation reservation) = CreateActiveReservation();

        _customerRepository.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        _reservationRepository.GetWithLockAsync(reservation.Id, Arg.Any<CancellationToken>()).Returns(reservation);
        _eventRepository.GetForTicketTypesWithShareLockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([activeEvent]);
        _ticketTypeRepository.GetByIdsAsync(Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType> { [ticketType.Id] = ticketType });

        var txId = new PaymentTransactionId(Guid.NewGuid());
        Money charged = Money.Create(100m, "USD").Value;
        _paymentService.ChargeAsync(charged).Returns(new PaymentResponse(txId, charged));

        int saveCalls = 0;
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            saveCalls++;
            if (saveCalls == 2)
            {
                throw new InvalidOperationException("Simulated PostgreSQL commit failure");
            }

            return Task.FromResult(1);
        });

        ConfirmReservationCommandHandler handler = CreateConfirmHandler();
        Result<Guid> result = await handler.Handle(new ConfirmReservationCommand(reservation.Id, customer.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        await _paymentService.Received(1).RefundAsync(txId, 100m);
        _reconciliationRepository.Received(1).Insert(Arg.Is<PaymentReconciliation>(
            r => r.TransactionId == txId.Value && r.Status == PaymentReconciliationStatus.Refunded));
    }

    [Fact]
    public async Task ConfirmReservation_ShouldRefundAndRelease_WhenReservationExpiresWhilePaymentIsInFlight()
    {
        (Customer customer, Event activeEvent, TicketType ticketType, TicketReservation reservation) = CreateActiveReservation();

        _reservationRepository.GetWithLockAsync(reservation.Id, Arg.Any<CancellationToken>()).Returns(reservation);
        _eventRepository.GetForTicketTypesWithShareLockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([activeEvent]);
        _ticketTypeRepository.GetByIdsWithLockAsync(Arg.Any<Guid[]>(), false, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType> { [ticketType.Id] = ticketType });

        var txId = new PaymentTransactionId(Guid.NewGuid());
        Money charged = Money.Create(100m, "USD").Value;
        _paymentService.ChargeAsync(charged).Returns(_ =>
        {
            // Advance clock past expiration while payment gateway is processing.
            _clock.UtcNow.Returns(Now.AddMinutes(15));
            return Task.FromResult(new PaymentResponse(txId, charged));
        });

        ConfirmReservationCommandHandler handler = CreateConfirmHandler();
        Result<Guid> result = await handler.Handle(new ConfirmReservationCommand(reservation.Id, customer.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ReservationErrors.Expired(reservation.Id));
        await _paymentService.Received(1).RefundAsync(txId, 100m);
        ticketType.AvailableQuantity.Should().Be(10m);
        _orderRepository.DidNotReceive().Insert(Arg.Any<Order>());
    }

    [Fact]
    public async Task ReleaseExpiredReservations_ShouldExpireAndRestoreInventory()
    {
        (_, _, TicketType ticketType, TicketReservation reservation) = CreateActiveReservation();
        _clock.UtcNow.Returns(Now.AddMinutes(15));

        _reservationRepository.GetExpiredBatchWithLockAsync(
                Arg.Any<DateTime>(),
                Arg.Any<DateTime>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns([reservation]);
        _ticketTypeRepository.GetByIdsWithLockAsync(Arg.Any<Guid[]>(), false, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TicketType> { [ticketType.Id] = ticketType });

        var handler = new ReleaseExpiredReservationsCommandHandler(
            _reservationRepository,
            _ticketTypeRepository,
            _clock,
            Options.Create(new ReservationOptions()),
            _unitOfWork);

        Result<int> result = await handler.Handle(new ReleaseExpiredReservationsCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1);
        reservation.Status.Should().Be(ReservationStatus.Expired);
        ticketType.AvailableQuantity.Should().Be(10m);
    }

    [Fact]
    public async Task ReconcilePayments_ShouldRetryPendingRefundAndMarkRefunded()
    {
        var txId = new PaymentTransactionId(Guid.NewGuid());
        var record = PaymentReconciliation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            txId,
            Money.Create(100m, "USD").Value,
            "Commit failed",
            Now);

        _reconciliationRepository.GetPendingBatchWithLockAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([record]);

        var handler = new ReconcilePaymentsCommandHandler(
            _reconciliationRepository,
            _paymentService,
            _clock,
            _unitOfWork,
            NullLogger<ReconcilePaymentsCommandHandler>.Instance);

        Result<int> result = await handler.Handle(new ReconcilePaymentsCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1);
        record.Status.Should().Be(PaymentReconciliationStatus.Refunded);
        await _paymentService.Received(1).RefundAsync(txId, 100m);
    }

    private ConfirmReservationCommandHandler CreateConfirmHandler() =>
        new(
            _customerRepository,
            _eventRepository,
            _ticketTypeRepository,
            _reservationRepository,
            _orderRepository,
            _paymentRepository,
            _reconciliationRepository,
            _paymentService,
            _clock,
            _unitOfWork,
            NullLogger<ConfirmReservationCommandHandler>.Instance);

    private static (Customer Customer, Event ActiveEvent, TicketType TicketType, TicketReservation Reservation)
        CreateActiveReservation()
    {
        var customer = Customer.Create(Guid.NewGuid(), Faker.Internet.Email(), "Grace", "Hopper");
        var activeEvent = Event.Create(Guid.NewGuid(), "Conf", "Desc", "Hall", Now.AddDays(5), null);
        TicketType ticketType = TicketType.Create(Guid.NewGuid(), activeEvent.Id, "GA", 50m, "USD", 10m).Value;

        TicketQuantity qty = TicketQuantity.Create(2m).Value;
        ticketType.UpdateQuantity(qty);

        TicketReservation reservation = TicketReservation.Create(customer, Now, Now.AddMinutes(10)).Value;
        reservation.AddItem(ticketType, qty);

        return (customer, activeEvent, ticketType, reservation);
    }
}
