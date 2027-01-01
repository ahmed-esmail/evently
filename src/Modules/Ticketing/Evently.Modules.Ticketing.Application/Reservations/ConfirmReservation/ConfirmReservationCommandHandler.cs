using System.Diagnostics;
using Evently.Common.Application.Clock;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Application.Diagnostics;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Microsoft.Extensions.Logging;

namespace Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;

internal sealed class ConfirmReservationCommandHandler(
    ICustomerRepository customerRepository,
    IEventRepository eventRepository,
    ITicketTypeRepository ticketTypeRepository,
    ITicketReservationRepository reservationRepository,
    IOrderRepository orderRepository,
    IPaymentRepository paymentRepository,
    IPaymentReconciliationRepository reconciliationRepository,
    IPaymentService paymentService,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork,
    ILogger<ConfirmReservationCommandHandler> logger) : ICommandHandler<ConfirmReservationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(
        ConfirmReservationCommand request,
        CancellationToken cancellationToken)
    {
        long startedTimestamp = Stopwatch.GetTimestamp();

        // Phase 1: Transition reservation to PaymentPending in a short DB transaction (no external I/O inside transaction).
        (Result<Money> beginResult, Guid? alreadyConfirmedOrderId, Guid[] ticketTypeIds) =
            await BeginPaymentPhaseAsync(request.ReservationId, request.CustomerId, cancellationToken);

        if (alreadyConfirmedOrderId.HasValue)
        {
            return Result.Success(alreadyConfirmedOrderId.Value);
        }

        if (beginResult.IsFailure)
        {
            TicketingMetrics.RecordCheckoutAttempt("failed", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
            return Result.Failure<Guid>(beginResult.Error);
        }

        Money totalToCharge = beginResult.Value;

        // Phase 2: Call external payment gateway OUTSIDE any database transaction or row lock.
        PaymentResponse? paymentResponse;
        Error? paymentError;
        string paymentOutcomeTag;

        try
        {
            paymentResponse = await paymentService.ChargeAsync(totalToCharge);
            if (paymentResponse.TransactionId.Value == Guid.Empty)
            {
                paymentError = PaymentErrors.MissingTransaction;
                paymentOutcomeTag = "failed";
            }
            else if (paymentResponse.Charged != totalToCharge)
            {
                paymentError = OrderErrors.PaymentMismatch;
                paymentOutcomeTag = "failed";
            }
            else
            {
                paymentError = null;
                paymentOutcomeTag = "succeeded";
            }
        }
        catch (TimeoutException)
        {
            paymentResponse = null;
            paymentError = PaymentErrors.TimedOut;
            paymentOutcomeTag = "timeout";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            paymentResponse = null;
            paymentError = PaymentErrors.TimedOut;
            paymentOutcomeTag = "timeout";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "External payment charge failed for reservation {ReservationId}.", request.ReservationId);
            paymentResponse = null;
            paymentError = PaymentErrors.Failed(exception.Message);
            paymentOutcomeTag = "failed";
        }

        TicketingMetrics.RecordPaymentAttempt(paymentOutcomeTag);

        if (paymentError is not null)
        {
            // If gateway issued a transaction for a mismatched amount, refund/reconcile it immediately.
            if (paymentResponse is not null && paymentResponse.TransactionId.Value != Guid.Empty)
            {
                await CompensateExternalChargeAsync(
                    request.ReservationId,
                    request.CustomerId,
                    paymentResponse.TransactionId,
                    paymentResponse.Charged,
                    paymentError.Description,
                    cancellationToken);
            }

            await CompensateFailedPaymentAsync(
                request.ReservationId,
                paymentError.Description,
                cancellationToken);

            TicketingMetrics.RecordCheckoutAttempt("failed", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
            return Result.Failure<Guid>(paymentError);
        }

        // Phase 3: Persist Order + Payment and confirm reservation in a short DB transaction.
        try
        {
            Result<Guid> confirmResult = await CommitConfirmedOrderAsync(
                request.ReservationId,
                request.CustomerId,
                ticketTypeIds,
                paymentResponse!,
                cancellationToken);

            if (confirmResult.IsFailure)
            {
                // Reservation expired or an event was canceled while payment was in flight: refund the external charge!
                await CompensateExternalChargeAsync(
                    request.ReservationId,
                    request.CustomerId,
                    paymentResponse!.TransactionId,
                    paymentResponse.Charged,
                    confirmResult.Error.Description,
                    cancellationToken);

                await CompensateFailedPaymentAsync(
                    request.ReservationId,
                    confirmResult.Error.Description,
                    cancellationToken);

                string outcome = confirmResult.Error.Code == "Events.Canceled" ? "canceled_event" : "failed";
                TicketingMetrics.RecordCheckoutAttempt(outcome, Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
                return confirmResult;
            }

            TicketingMetrics.RecordReservationConfirmed();
            TicketingMetrics.RecordCheckoutAttempt("succeeded", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
            return confirmResult;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogCritical(
                exception,
                "Local persistence failed after external payment {TransactionId} succeeded for reservation {ReservationId}. Initiating compensation and reconciliation.",
                paymentResponse!.TransactionId.Value,
                request.ReservationId);

            await CompensateExternalChargeAsync(
                request.ReservationId,
                request.CustomerId,
                paymentResponse.TransactionId,
                paymentResponse.Charged,
                $"Local persistence failed after charge: {exception.Message}",
                CancellationToken.None);

            TicketingMetrics.RecordCheckoutAttempt("failed", Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds);
            return Result.Failure<Guid>(PaymentErrors.Failed("Order persistence failed after payment; a compensating refund has been initiated."));
        }
    }

    private async Task<(Result<Money> BeginResult, Guid? AlreadyConfirmedOrderId, Guid[] TicketTypeIds)>
        BeginPaymentPhaseAsync(Guid reservationId, Guid customerId, CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        TicketReservation? reservation = await reservationRepository.GetWithLockAsync(reservationId, cancellationToken);
        if (reservation is null || reservation.CustomerId != customerId)
        {
            return (Result.Failure<Money>(ReservationErrors.NotFound(reservationId)), null, []);
        }

        if (reservation.Status == ReservationStatus.Confirmed && reservation.OrderId.HasValue)
        {
            await transaction.CommitAsync(cancellationToken);
            return (Result.Success(Money.Create(reservation.TotalPrice, reservation.Currency).Value), reservation.OrderId.Value, []);
        }

        Guid[] ticketTypeIds = reservation.Items
            .Select(i => i.TicketTypeId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        DateTime utcNow = clock.UtcNow;

        if (reservation.Status == ReservationStatus.Active && reservation.IsExpired(utcNow))
        {
            Result expire = reservation.Expire(utcNow);
            if (expire.IsSuccess)
            {
                await ReleaseInventoryAsync(reservation, ticketTypeIds, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                TicketingMetrics.RecordReservationExpired();
            }

            return (Result.Failure<Money>(ReservationErrors.Expired(reservation.Id)), null, []);
        }

        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        Event? canceledEvent = events.FirstOrDefault(e => e.Canceled);
        if (canceledEvent is not null)
        {
            if (reservation.Status == ReservationStatus.Active)
            {
                Result release = reservation.Release(utcNow);
                if (release.IsSuccess)
                {
                    await ReleaseInventoryAsync(reservation, ticketTypeIds, cancellationToken);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    TicketingMetrics.RecordReservationReleased();
                }
            }

            return (Result.Failure<Money>(EventErrors.Canceled(canceledEvent.Id)), null, []);
        }

        Result<Money> total = reservation.BeginPayment(utcNow);
        if (total.IsFailure)
        {
            return (total, null, []);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (total, null, ticketTypeIds);
    }

    private async Task<Result<Guid>> CommitConfirmedOrderAsync(
        Guid reservationId,
        Guid customerId,
        Guid[] ticketTypeIds,
        PaymentResponse paymentResponse,
        CancellationToken cancellationToken)
    {
        await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        TicketReservation? reservation = await reservationRepository.GetWithLockAsync(reservationId, cancellationToken);
        if (reservation is null || reservation.CustomerId != customerId)
        {
            return Result.Failure<Guid>(ReservationErrors.NotFound(reservationId));
        }

        if (reservation.Status == ReservationStatus.Confirmed && reservation.OrderId.HasValue)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(reservation.OrderId.Value);
        }

        DateTime utcNow = clock.UtcNow;

        if (reservation.Status != ReservationStatus.PaymentPending)
        {
            return Result.Failure<Guid>(
                reservation.Status == ReservationStatus.Expired
                    ? ReservationErrors.Expired(reservation.Id)
                    : ReservationErrors.InvalidStatus);
        }

        if (reservation.IsExpired(utcNow))
        {
            return Result.Failure<Guid>(ReservationErrors.Expired(reservation.Id));
        }

        IReadOnlyCollection<Event> events = await eventRepository.GetForTicketTypesWithShareLockAsync(
            ticketTypeIds,
            cancellationToken);

        Event? canceledEvent = events.FirstOrDefault(e => e.Canceled);
        if (canceledEvent is not null)
        {
            return Result.Failure<Guid>(EventErrors.Canceled(canceledEvent.Id));
        }

        Customer? customer = await customerRepository.GetAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return Result.Failure<Guid>(CustomerErrors.NotFound(customerId));
        }

        IReadOnlyDictionary<Guid, TicketType> ticketTypesById =
            await ticketTypeRepository.GetByIdsAsync(ticketTypeIds, cancellationToken);

        var order = Order.Create(customer, utcNow, reservation.IdempotencyKey);

        foreach (TicketReservationItem item in reservation.Items.OrderBy(i => i.TicketTypeId))
        {
            if (!ticketTypesById.TryGetValue(item.TicketTypeId, out TicketType? ticketType))
            {
                return Result.Failure<Guid>(TicketTypeErrors.NotFound(item.TicketTypeId));
            }

            Result<TicketQuantity> quantity = TicketQuantity.Create(item.Quantity);
            if (quantity.IsFailure)
            {
                return Result.Failure<Guid>(OrderErrors.InvalidQuantity);
            }

            Result addItem = order.AddItem(ticketType, quantity.Value);
            if (addItem.IsFailure)
            {
                return Result.Failure<Guid>(addItem.Error);
            }
        }

        Result<Money> orderTotal = order.BeginPayment();
        if (orderTotal.IsFailure)
        {
            return Result.Failure<Guid>(orderTotal.Error);
        }

        Result paid = order.MarkAsPaid(paymentResponse.Charged);
        if (paid.IsFailure)
        {
            return Result.Failure<Guid>(paid.Error);
        }

        Result recordedPayment = reservation.RecordExternalPayment(paymentResponse.TransactionId);
        if (recordedPayment.IsFailure)
        {
            return Result.Failure<Guid>(recordedPayment.Error);
        }

        Result confirmed = reservation.Confirm(order.Id, utcNow);
        if (confirmed.IsFailure)
        {
            return Result.Failure<Guid>(confirmed.Error);
        }

        var payment = Payment.Create(order, paymentResponse.TransactionId, paymentResponse.Charged, utcNow);
        orderRepository.Insert(order);
        paymentRepository.Insert(payment);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(order.Id);
    }

    private async Task CompensateFailedPaymentAsync(
        Guid reservationId,
        string reason,
        CancellationToken cancellationToken)
    {
        try
        {
            await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

            TicketReservation? reservation = await reservationRepository.GetWithLockAsync(reservationId, cancellationToken);
            if (reservation is null || reservation.Status != ReservationStatus.PaymentPending)
            {
                return;
            }

            Result failed = reservation.MarkPaymentFailed(reason, clock.UtcNow);
            if (failed.IsFailure)
            {
                return;
            }

            Guid[] ticketTypeIds = reservation.Items
                .Select(i => i.TicketTypeId)
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            await ReleaseInventoryAsync(reservation, ticketTypeIds, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            TicketingMetrics.RecordReservationReleased();
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to compensate reservation {ReservationId} immediately; background expiration job will reclaim inventory.",
                reservationId);
        }
    }

    private async Task CompensateExternalChargeAsync(
        Guid reservationId,
        Guid customerId,
        PaymentTransactionId transactionId,
        Money amount,
        string reason,
        CancellationToken cancellationToken)
    {
        DateTime utcNow = clock.UtcNow;
        var reconciliation = PaymentReconciliation.Create(
            reservationId,
            customerId,
            transactionId,
            amount,
            reason,
            utcNow);

        try
        {
            await paymentService.RefundAsync(transactionId, amount.Amount);
            reconciliation.MarkRefunded(clock.UtcNow);
            TicketingMetrics.RecordPaymentAttempt("reconciled");
        }
        catch (Exception refundException)
        {
            logger.LogError(
                refundException,
                "Immediate compensating refund failed for transaction {TransactionId}; persisting pending reconciliation.",
                transactionId.Value);
            reconciliation.RecordAttemptFailure(refundException.Message);
        }

        try
        {
            await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
            reconciliationRepository.Insert(reconciliation);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception dbException)
        {
            logger.LogCritical(
                dbException,
                "Unable to persist payment reconciliation record for transaction {TransactionId} (status={Status}).",
                transactionId.Value,
                reconciliation.Status);
        }
    }

    private async Task ReleaseInventoryAsync(
        TicketReservation reservation,
        Guid[] ticketTypeIds,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<Guid, TicketType> ticketTypesById =
            await ticketTypeRepository.GetByIdsWithLockAsync(
                ticketTypeIds,
                failFastOnContention: false,
                cancellationToken);

        foreach (TicketReservationItem item in reservation.Items)
        {
            if (ticketTypesById.TryGetValue(item.TicketTypeId, out TicketType? ticketType))
            {
                Result<TicketQuantity> quantity = TicketQuantity.Create(item.Quantity);
                if (quantity.IsSuccess)
                {
                    ticketType.Release(quantity.Value);
                }
            }
        }
    }
}
