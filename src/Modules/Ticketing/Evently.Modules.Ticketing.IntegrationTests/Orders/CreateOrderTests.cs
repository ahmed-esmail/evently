using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Carts.AddItemToCart;
using Evently.Modules.Ticketing.Application.Events.CancelEvent;
using Evently.Modules.Ticketing.Application.Orders.CreateOrder;
using Evently.Modules.Ticketing.Application.Payments.RefundPaymentsForEvent;
using Evently.Modules.Ticketing.Application.Tickets.CreateTicketBatch;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.IntegrationTests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.Ticketing.IntegrationTests.Orders;

public class CreateOrderTests : BaseIntegrationTest
{
    public CreateOrderTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Should_ReturnFailure_WhenCustomerDoesNotExist()
    {
        //Arrange
        var command = new CreateOrderCommand(Guid.NewGuid());

        //Act
        Result result = await Sender.Send(command);

        //Assert
        result.Error.Should().Be(CustomerErrors.NotFound(command.CustomerId));
    }

    [Fact]
    public async Task Should_ReturnFailure_WhenCartIsEmpty()
    {
        //Arrange
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());

        var command = new CreateOrderCommand(customerId);

        //Act
        Result result = await Sender.Send(command);

        //Assert
        result.Error.Should().Be(CartErrors.Empty);
    }

    [Fact]
    public async Task Should_ReturnFailure_WhenStaleCartContainsCanceledEvent()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var canceledEventId = Guid.NewGuid();
        var activeEventId = Guid.NewGuid();
        var canceledTicketTypeId = Guid.NewGuid();
        var activeTicketTypeId = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(canceledEventId, (canceledTicketTypeId, 100m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(activeEventId, (activeTicketTypeId, 50m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, canceledTicketTypeId, 1m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, activeTicketTypeId, 2m))).IsSuccess.Should().BeTrue();

        using (IServiceScope cancellationScope = Factory.Services.CreateScope())
        {
            ISender cancellationSender = cancellationScope.ServiceProvider.GetRequiredService<ISender>();
            (await cancellationSender.Send(new CancelEventCommand(canceledEventId))).IsSuccess.Should().BeTrue();
        }

        Result result = await Sender.Send(new CreateOrderCommand(customerId));

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(EventErrors.Canceled(canceledEventId));

        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        int orderCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM ticketing.orders WHERE customer_id = @CustomerId",
            new { CustomerId = customerId });
        decimal activeAvailable = await connection.ExecuteScalarAsync<decimal>(
            "SELECT available_quantity FROM ticketing.ticket_types WHERE id = @TicketTypeId",
            new { TicketTypeId = activeTicketTypeId });

        orderCount.Should().Be(0);
        activeAvailable.Should().Be(10m);
    }

    [Fact]
    public async Task Should_IssueOnlyValidOtherEventTickets_WhenOneEventCanceledBeforeDelayedTicketIssuance()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var canceledEventId = Guid.NewGuid();
        var activeEventId = Guid.NewGuid();
        var canceledTicketTypeId = Guid.NewGuid();
        var activeTicketTypeId = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(canceledEventId, (canceledTicketTypeId, 100m, 10m));
        await Sender.CreateEventWithTicketTypesAsync(activeEventId, (activeTicketTypeId, 50m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, canceledTicketTypeId, 2m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new AddItemToCartCommand(customerId, activeTicketTypeId, 3m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        Guid orderId = await GetSingleOrderIdForCustomerAsync(customerId);

        // Cancel one event before delayed CreateTicketBatchCommand runs.
        (await Sender.Send(new CancelEventCommand(canceledEventId))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new RefundPaymentsForEventCommand(canceledEventId))).IsSuccess.Should().BeTrue();

        Result issueResult = await Sender.Send(new CreateTicketBatchCommand(orderId));
        issueResult.IsSuccess.Should().BeTrue();

        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        List<Guid> ticketEventIds = (await connection.QueryAsync<Guid>(
            "SELECT event_id FROM ticketing.tickets WHERE order_id = @OrderId",
            new { OrderId = orderId })).AsList();

        ticketEventIds.Should().HaveCount(3);
        ticketEventIds.Should().OnlyContain(id => id == activeEventId);
    }

    [Fact]
    public async Task Should_IssueNoTickets_WhenSingleEventOrderCanceledBeforeDelayedTicketIssuance()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 100m, 10m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 2m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId))).IsSuccess.Should().BeTrue();

        Guid orderId = await GetSingleOrderIdForCustomerAsync(customerId);

        using (IServiceScope cancellationScope = Factory.Services.CreateScope())
        {
            ISender cancellationSender = cancellationScope.ServiceProvider.GetRequiredService<ISender>();
            (await cancellationSender.Send(new CancelEventCommand(eventId))).IsSuccess.Should().BeTrue();
        }

        Result issueResult = await Sender.Send(new CreateTicketBatchCommand(orderId));
        issueResult.IsSuccess.Should().BeTrue();

        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        int ticketCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM ticketing.tickets WHERE order_id = @OrderId",
            new { OrderId = orderId });

        ticketCount.Should().Be(0);
    }

    [Fact]
    public async Task Should_CoordinateOrderCreationAndCancellation_WhenExecutedConcurrently()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();

        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 100m, 10m));
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 1m))).IsSuccess.Should().BeTrue();

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result> createOrderTask = Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new CreateOrderCommand(customerId));
        });
        Task<Result> cancelEventTask = Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new CancelEventCommand(eventId));
        });

        startGate.SetResult();
        Result createOrderResult = await createOrderTask;
        Result cancelEventResult = await cancelEventTask;

        cancelEventResult.IsSuccess.Should().BeTrue();

        if (createOrderResult.IsFailure)
        {
            createOrderResult.Error.Should().Be(EventErrors.Canceled(eventId));
        }
        else
        {
            Guid orderId = await GetSingleOrderIdForCustomerAsync(customerId);
            (await Sender.Send(new RefundPaymentsForEventCommand(eventId))).IsSuccess.Should().BeTrue();
            (await Sender.Send(new CreateTicketBatchCommand(orderId))).IsSuccess.Should().BeTrue();

            using IServiceScope verifyScope = Factory.Services.CreateScope();
            IDbConnectionFactory connectionFactory = verifyScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
            await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

            decimal amountRefunded = await connection.QuerySingleAsync<decimal>(
                "SELECT amount_refunded FROM ticketing.payments WHERE order_id = @OrderId",
                new { OrderId = orderId });
            int ticketCount = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM ticketing.tickets WHERE order_id = @OrderId",
                new { OrderId = orderId });

            amountRefunded.Should().Be(100m);
            ticketCount.Should().Be(0);
        }
    }

    private async Task<Guid> GetSingleOrderIdForCustomerAsync(Guid customerId)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        return await connection.QuerySingleAsync<Guid>(
            "SELECT id FROM ticketing.orders WHERE customer_id = @CustomerId",
            new { CustomerId = customerId });
    }
}
