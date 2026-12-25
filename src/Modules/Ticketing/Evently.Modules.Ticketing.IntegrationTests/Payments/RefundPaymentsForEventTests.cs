using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Carts.AddItemToCart;
using Evently.Modules.Ticketing.Application.Events.CancelEvent;
using Evently.Modules.Ticketing.Application.Orders.CreateOrder;
using Evently.Modules.Ticketing.Application.Payments.RefundPayment;
using Evently.Modules.Ticketing.Application.Payments.RefundPaymentsForEvent;
using Evently.Modules.Ticketing.Application.TicketTypes.UpdateTicketTypePrice;
using Evently.Modules.Ticketing.Application.Tickets.CreateTicketBatch;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.IntegrationTests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.Ticketing.IntegrationTests.Payments;

public class RefundPaymentsForEventTests : BaseIntegrationTest
{
    public RefundPaymentsForEventTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Should_RefundOnlyPaidOrderItemsForCanceledEvent_WhenOrderSpansMultipleEventsAndLinesAndPriceChanges()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventA = Guid.NewGuid();
        var eventB = Guid.NewGuid();
        var ticketTypeA1 = Guid.NewGuid();
        var ticketTypeA2 = Guid.NewGuid();
        var ticketTypeB1 = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(
            eventA,
            (ticketTypeA1, 50m, 10m),
            (ticketTypeA2, 75m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(
            eventB,
            (ticketTypeB1, 120m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeA1, 2m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeA2, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeB1, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        // Mutate ticket type price after payment to verify refund uses paid order_item.price.
        (await Sender.Send(new UpdateTicketTypePriceCommand(ticketTypeA1, 999m))).IsSuccess.Should().BeTrue();

        (await Sender.Send(new CancelEventCommand(eventA))).IsSuccess.Should().BeTrue();

        Result firstRefund = await Sender.Send(new RefundPaymentsForEventCommand(eventA));
        firstRefund.IsSuccess.Should().BeTrue();

        PaymentRow paymentAfterEventA = await GetSinglePaymentForCustomerAsync(customerId);
        paymentAfterEventA.Amount.Should().Be(295m);
        paymentAfterEventA.AmountRefunded.Should().Be(175m);
        paymentAfterEventA.Status.Should().Be(OrderStatus.PartiallyRefunded);

        // Retrying the same event refund must be idempotent and leave Event B funds untouched.
        Result retryRefund = await Sender.Send(new RefundPaymentsForEventCommand(eventA));
        retryRefund.IsSuccess.Should().BeTrue();

        PaymentRow paymentAfterRetry = await GetSinglePaymentForCustomerAsync(customerId);
        paymentAfterRetry.AmountRefunded.Should().Be(175m);
        (await CountEventRefundRowsAsync(paymentAfterRetry.Id)).Should().Be(1);

        // Canceling Event B later refunds the remaining Event B portion.
        (await Sender.Send(new CancelEventCommand(eventB))).IsSuccess.Should().BeTrue();
        Result secondEventRefund = await Sender.Send(new RefundPaymentsForEventCommand(eventB));
        secondEventRefund.IsSuccess.Should().BeTrue();

        PaymentRow paymentAfterEventB = await GetSinglePaymentForCustomerAsync(customerId);
        paymentAfterEventB.AmountRefunded.Should().Be(295m);
        paymentAfterEventB.Status.Should().Be(OrderStatus.Refunded);
        (await CountEventRefundRowsAsync(paymentAfterEventB.Id)).Should().Be(2);
    }

    [Fact]
    public async Task Should_CapByRemainingBalance_WhenPaymentAlreadyHasPartialRefund()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventA = Guid.NewGuid();
        var eventB = Guid.NewGuid();
        var ticketTypeA = Guid.NewGuid();
        var ticketTypeB = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(eventA, (ticketTypeA, 100m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(eventB, (ticketTypeB, 200m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeA, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeB, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        PaymentRow initialPayment = await GetSinglePaymentForCustomerAsync(customerId);
        initialPayment.Status.Should().Be(OrderStatus.Paid);
        (await Sender.Send(new RefundPaymentCommand(initialPayment.Id, 250m))).IsSuccess.Should().BeTrue();
        (await GetSinglePaymentForCustomerAsync(customerId)).Status.Should().Be(OrderStatus.PartiallyRefunded);

        (await Sender.Send(new CancelEventCommand(eventA))).IsSuccess.Should().BeTrue();
        Result eventRefund = await Sender.Send(new RefundPaymentsForEventCommand(eventA));
        eventRefund.IsSuccess.Should().BeTrue();

        PaymentRow afterRefund = await GetSinglePaymentForCustomerAsync(customerId);
        afterRefund.AmountRefunded.Should().Be(300m);
        afterRefund.Status.Should().Be(OrderStatus.Refunded);

        Result retry = await Sender.Send(new RefundPaymentsForEventCommand(eventA));
        retry.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Should_PreventDoubleRefund_WhenSameEventRefundRunsConcurrently()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventA = Guid.NewGuid();
        var eventB = Guid.NewGuid();
        var ticketTypeA = Guid.NewGuid();
        var ticketTypeB = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(eventA, (ticketTypeA, 100m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(eventB, (ticketTypeB, 200m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeA, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeB, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CancelEventCommand(eventA))).IsSuccess.Should().BeTrue();

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result>[] tasks = Enumerable.Range(0, 4)
            .Select(_ => Task.Run(async () =>
            {
                using IServiceScope scope = Factory.Services.CreateScope();
                ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
                await startGate.Task;
                return await scopedSender.Send(new RefundPaymentsForEventCommand(eventA));
            }))
            .ToArray();

        startGate.SetResult();
        Result[] results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => r.IsSuccess);

        PaymentRow payment = await GetSinglePaymentForCustomerAsync(customerId);
        payment.AmountRefunded.Should().Be(100m);
        payment.Status.Should().Be(OrderStatus.PartiallyRefunded);
        (await CountEventRefundRowsAsync(payment.Id)).Should().Be(1);
        (await CountPaymentRefundOutboxEventsAsync(payment.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Should_RefundBothEventsAccurately_WhenTwoEventsInMixedOrderRefundConcurrently()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventA = Guid.NewGuid();
        var eventB = Guid.NewGuid();
        var ticketTypeA = Guid.NewGuid();
        var ticketTypeB = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(eventA, (ticketTypeA, 100m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(eventB, (ticketTypeB, 200m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeA, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeB, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CancelEventCommand(eventA))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CancelEventCommand(eventB))).IsSuccess.Should().BeTrue();

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result> refundA = Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new RefundPaymentsForEventCommand(eventA));
        });
        Task<Result> refundB = Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new RefundPaymentsForEventCommand(eventB));
        });

        startGate.SetResult();
        Result[] results = await Task.WhenAll(refundA, refundB);

        results.Should().OnlyContain(r => r.IsSuccess);

        PaymentRow payment = await GetSinglePaymentForCustomerAsync(customerId);
        payment.AmountRefunded.Should().Be(300m);
        payment.Status.Should().Be(OrderStatus.Refunded);
        (await CountEventRefundRowsAsync(payment.Id)).Should().Be(2);
        (await CountPaymentRefundOutboxEventsAsync(payment.Id)).Should().Be(2);
    }

    [Fact]
    public async Task FullManualRefundInAnotherScope_ShouldBlockDelayedIssuanceForAnActiveEvent()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(Guid.NewGuid(), (ticketTypeId, 50m, 10m));
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        PaymentRow payment = await GetSinglePaymentForCustomerAsync(customerId);
        using IServiceScope scope = Factory.Services.CreateScope();
        ISender refundSender = scope.ServiceProvider.GetRequiredService<ISender>();
        (await refundSender.Send(new RefundPaymentCommand(payment.Id, 50m))).IsSuccess.Should().BeTrue();
        (await GetSinglePaymentForCustomerAsync(customerId)).Status.Should().Be(OrderStatus.Refunded);

        IDbConnectionFactory factory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await factory.OpenConnectionAsync();
        Guid orderId = await connection.QuerySingleAsync<Guid>(
            "SELECT order_id FROM ticketing.payments WHERE id = @Id", new { payment.Id });

        (await Sender.Send(new CreateTicketBatchCommand(orderId))).IsSuccess.Should().BeTrue();
        int count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM ticketing.tickets WHERE order_id = @OrderId", new { OrderId = orderId });
        count.Should().Be(0);
    }

    [Fact]
    public async Task ConcurrentManualRefundsOnSplitPayments_ShouldFullyRefundOrder()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(Guid.NewGuid(), (ticketTypeId, 100m, 10m));
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        PaymentRow payment = await GetSinglePaymentForCustomerAsync(customerId);
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory factory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await factory.OpenConnectionAsync();
        var secondId = Guid.NewGuid();
        const string splitPayment =
            """
            WITH first_payment AS (
                UPDATE ticketing.payments SET amount = 50 WHERE id = @Id
                RETURNING order_id, currency, created_at_utc
            )
            INSERT INTO ticketing.payments (id, order_id, transaction_id, amount, currency, created_at_utc)
            SELECT @SecondId, order_id, @TransactionId, 50, currency, created_at_utc FROM first_payment
            RETURNING order_id
            """;
        Guid orderId = await connection.QuerySingleAsync<Guid>(
            splitPayment, new { payment.Id, SecondId = secondId, TransactionId = Guid.NewGuid() });

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Result> RefundAsync(Guid id)
        {
            using IServiceScope refundScope = Factory.Services.CreateScope();
            ISender sender = refundScope.ServiceProvider.GetRequiredService<ISender>();
            await gate.Task;
            return await sender.Send(new RefundPaymentCommand(id, 50m));
        }

        Task<Result> first = RefundAsync(payment.Id);
        Task<Result> second = RefundAsync(secondId);
        gate.SetResult();
        Result[] results = await Task.WhenAll(first, second);

        results.Should().OnlyContain(result => result.IsSuccess);
        OrderStatus status = await connection.QuerySingleAsync<OrderStatus>(
            "SELECT status FROM ticketing.orders WHERE id = @OrderId", new { OrderId = orderId });
        status.Should().Be(OrderStatus.Refunded);
        decimal refunded = await connection.QuerySingleAsync<decimal>(
            "SELECT SUM(amount_refunded) FROM ticketing.payments WHERE order_id = @OrderId", new { OrderId = orderId });
        refunded.Should().Be(100m);
    }

    private async Task<PaymentRow> GetSinglePaymentForCustomerAsync(Guid customerId)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        const string sql =
            """
            SELECT p.id AS Id, p.amount AS Amount, p.amount_refunded AS AmountRefunded, o.status AS Status
            FROM ticketing.payments p
            INNER JOIN ticketing.orders o ON o.id = p.order_id
            WHERE o.customer_id = @CustomerId
            """;

        return await connection.QuerySingleAsync<PaymentRow>(sql, new { CustomerId = customerId });
    }

    private async Task<int> CountEventRefundRowsAsync(Guid paymentId)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        const string sql =
            """
            SELECT COUNT(*)
            FROM ticketing.payment_event_refunds
            WHERE payment_id = @PaymentId
            """;

        return await connection.ExecuteScalarAsync<int>(sql, new { PaymentId = paymentId });
    }

    private async Task<int> CountPaymentRefundOutboxEventsAsync(Guid paymentId)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        const string sql =
            """
            SELECT COUNT(*)
            FROM ticketing.outbox_messages
            WHERE type IN (@PartialType, @FullType)
              AND content::text LIKE @PaymentIdPattern
            """;

        return await connection.ExecuteScalarAsync<int>(
            sql,
            new
            {
                PartialType = nameof(PaymentPartiallyRefundedDomainEvent),
                FullType = nameof(PaymentRefundedDomainEvent),
                PaymentIdPattern = $"%{paymentId}%"
            });
    }

    private sealed record PaymentRow(Guid Id, decimal Amount, decimal? AmountRefunded, OrderStatus Status);
}
