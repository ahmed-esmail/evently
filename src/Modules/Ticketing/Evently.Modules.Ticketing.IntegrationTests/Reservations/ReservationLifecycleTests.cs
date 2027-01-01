using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Application.Idempotency;
using Evently.Common.Domain;
using Evently.Modules.Ticketing.Application.Carts;
using Evently.Modules.Ticketing.Application.Carts.AddItemToCart;
using Evently.Modules.Ticketing.Application.Carts.GetCart;
using Evently.Modules.Ticketing.Application.Events.CancelEvent;
using Evently.Modules.Ticketing.Application.Orders.CreateOrder;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;
using Evently.Modules.Ticketing.Application.Reservations.CreateReservation;
using Evently.Modules.Ticketing.Application.Reservations.GetReservation;
using Evently.Modules.Ticketing.Application.Reservations.ReleaseExpiredReservations;
using Evently.Modules.Ticketing.Application.Reservations.ReleaseReservation;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.IntegrationTests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.Ticketing.IntegrationTests.Reservations;

public sealed class ReservationLifecycleTests : BaseIntegrationTest
{
    public ReservationLifecycleTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task ConcurrentCheckout_100CustomersForLastTicket_ShouldAllowStrictlyOneSuccess()
    {
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 100m, 1m));

        const int customerCount = 100;
        var customerIds = new List<Guid>(customerCount);
        for (int i = 0; i < customerCount; i++)
        {
            Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
            customerIds.Add(customerId);
            (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 1m))).IsSuccess.Should().BeTrue();
        }

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<Result>[] checkoutTasks = customerIds.Select(customerId => Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new CreateOrderCommand(customerId, Guid.NewGuid()));
        })).ToArray();

        startGate.SetResult();
        Result[] results = await Task.WhenAll(checkoutTasks);

        results.Count(r => r.IsSuccess).Should().Be(1);
        results.Where(r => r.IsFailure).Should().AllSatisfy(r =>
            r.Error.Code.Should().BeOneOf("TicketTypes.NotEnoughQuantity", "TicketTypes.InventoryContested"));

        using IServiceScope verifyScope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = verifyScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        decimal availableQuantity = await connection.ExecuteScalarAsync<decimal>(
            "SELECT available_quantity FROM ticketing.ticket_types WHERE id = @TicketTypeId",
            new { TicketTypeId = ticketTypeId });
        int orderCount = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(DISTINCT o.id)
            FROM ticketing.orders o
            INNER JOIN ticketing.order_items oi ON oi.order_id = o.id
            WHERE oi.ticket_type_id = @TicketTypeId
            """,
            new { TicketTypeId = ticketTypeId });

        availableQuantity.Should().Be(0m);
        orderCount.Should().Be(1);
    }

    [Fact]
    public async Task ConcurrentCartAdditions_ShouldPreserveExactTotalInRedis()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 50m, 100m));

        const int parallelCalls = 20;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<Result>[] tasks = Enumerable.Range(0, parallelCalls).Select(_ => Task.Run(async () =>
        {
            using IServiceScope scope = Factory.Services.CreateScope();
            ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
            await startGate.Task;
            return await scopedSender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 1m));
        })).ToArray();

        startGate.SetResult();
        Result[] results = await Task.WhenAll(tasks);

        results.Should().AllSatisfy(r => r.IsSuccess.Should().BeTrue());

        Result<Cart> cartResult = await Sender.Send(new GetCartQuery(customerId));
        cartResult.IsSuccess.Should().BeTrue();
        cartResult.Value.Items.Should().ContainSingle(i => i.TicketTypeId == ticketTypeId && i.Quantity == parallelCalls);
    }

    [Fact]
    public async Task ExplicitReservation_ShouldReserveConfirmAndSupportReleaseAndExpiration()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 80m, 10m));

        // 1. Reserve 3 tickets, then explicitly release -> inventory returns to 10
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 3m))).IsSuccess.Should().BeTrue();
        Result<ReservationResponse> firstReservation = await Sender.Send(new CreateReservationCommand(customerId));
        firstReservation.IsSuccess.Should().BeTrue();
        firstReservation.Value.Status.Should().Be(ReservationStatus.Active);

        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(7m);

        Result<ReservationResponse> fetched = await Sender.Send(new GetReservationQuery(firstReservation.Value.Id, customerId));
        fetched.IsSuccess.Should().BeTrue();
        fetched.Value.Items.Should().ContainSingle(i => i.Quantity == 3m);

        (await Sender.Send(new ReleaseReservationCommand(firstReservation.Value.Id, customerId))).IsSuccess.Should().BeTrue();
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(10m);

        // 2. Reserve 4 tickets, force expiration in DB, run expiration command -> inventory returns to 10
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 4m))).IsSuccess.Should().BeTrue();
        Result<ReservationResponse> expiringReservation = await Sender.Send(new CreateReservationCommand(customerId));
        expiringReservation.IsSuccess.Should().BeTrue();
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(6m);

        using (IServiceScope expireScope = Factory.Services.CreateScope())
        {
            IDbConnectionFactory connectionFactory = expireScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
            await using DbConnection connection = await connectionFactory.OpenConnectionAsync();
            await connection.ExecuteAsync(
                "UPDATE ticketing.ticket_reservations SET expires_at_utc = @Past WHERE id = @Id",
                new { Past = DateTime.UtcNow.AddMinutes(-5), expiringReservation.Value.Id });
        }

        Result<int> expiredCount = await Sender.Send(new ReleaseExpiredReservationsCommand());
        expiredCount.IsSuccess.Should().BeTrue();
        expiredCount.Value.Should().BeGreaterThanOrEqualTo(1);
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(10m);

        Result<Guid> confirmExpired = await Sender.Send(
            new ConfirmReservationCommand(expiringReservation.Value.Id, customerId));
        confirmExpired.IsFailure.Should().BeTrue();

        // 3. Reserve 2 tickets and confirm -> order created, inventory remains 8
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 2m))).IsSuccess.Should().BeTrue();
        Result<ReservationResponse> confirmedReservation = await Sender.Send(new CreateReservationCommand(customerId));
        confirmedReservation.IsSuccess.Should().BeTrue();

        Result<Guid> orderIdResult = await Sender.Send(
            new ConfirmReservationCommand(confirmedReservation.Value.Id, customerId));
        orderIdResult.IsSuccess.Should().BeTrue();
        orderIdResult.Value.Should().NotBeEmpty();
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(8m);
    }

    [Fact]
    public async Task ConfirmReservation_ShouldRejectAndReleaseInventory_WhenEventCanceledWhileReservationActive()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 60m, 5m));

        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 2m))).IsSuccess.Should().BeTrue();
        Result<ReservationResponse> reservation = await Sender.Send(new CreateReservationCommand(customerId));
        reservation.IsSuccess.Should().BeTrue();
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(3m);

        using (IServiceScope cancelScope = Factory.Services.CreateScope())
        {
            ISender cancelSender = cancelScope.ServiceProvider.GetRequiredService<ISender>();
            (await cancelSender.Send(new CancelEventCommand(eventId))).IsSuccess.Should().BeTrue();
        }

        Result<Guid> confirm = await Sender.Send(new ConfirmReservationCommand(reservation.Value.Id, customerId));
        confirm.IsFailure.Should().BeTrue();
        confirm.Error.Should().Be(EventErrors.Canceled(eventId));
        (await GetAvailableQuantityAsync(ticketTypeId)).Should().Be(5m);
    }

    [Fact]
    public async Task DurableCheckoutIdempotency_AndPostgresIdempotencyStore_ShouldPreventDuplicates()
    {
        Guid customerId = await Sender.CreateCustomerAsync(Guid.NewGuid());
        var eventId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        await Sender.CreateEventWithTicketTypesAsync(eventId, (ticketTypeId, 50m, 10m));

        var idempotencyKey = Guid.NewGuid();
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 2m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId, idempotencyKey))).IsSuccess.Should().BeTrue();

        // Retry with the same IdempotencyKey after order commit (even with new cart items) must be a no-op.
        (await Sender.Send(new AddItemToCartCommand(customerId, ticketTypeId, 2m))).IsSuccess.Should().BeTrue();
        (await Sender.Send(new CreateOrderCommand(customerId, idempotencyKey))).IsSuccess.Should().BeTrue();

        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        int orderCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM ticketing.orders WHERE customer_id = @CustomerId AND idempotency_key = @Key",
            new { CustomerId = customerId, Key = idempotencyKey });
        orderCount.Should().Be(1);

        // Verify PostgresIdempotencyStore directly for distributed lock acquisition, replay, and payload mismatch.
        IIdempotencyStore store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        string storeKey = $"integration:test:{Guid.NewGuid():N}";

        IdempotencyAcquireResult first = await store.TryAcquireAsync(
            new IdempotencyRequest(storeKey, "HASH-A", TimeSpan.FromMinutes(1)));
        first.Status.Should().Be(IdempotencyAcquireStatus.Acquired);

        IdempotencyAcquireResult concurrent = await store.TryAcquireAsync(
            new IdempotencyRequest(storeKey, "HASH-A", TimeSpan.FromMinutes(1)));
        concurrent.Status.Should().Be(IdempotencyAcquireStatus.InProgress);

        await store.CompleteAsync(
            storeKey,
            new IdempotencyRecord(200, "{\"ok\":true}", "application/json", "HASH-A"),
            TimeSpan.FromMinutes(10));

        IdempotencyAcquireResult replayed = await store.TryAcquireAsync(
            new IdempotencyRequest(storeKey, "HASH-A", TimeSpan.FromMinutes(1)));
        replayed.Status.Should().Be(IdempotencyAcquireStatus.Completed);
        replayed.Record!.ResponseJson.Should().Be("{\"ok\":true}");

        IdempotencyAcquireResult mismatch = await store.TryAcquireAsync(
            new IdempotencyRequest(storeKey, "HASH-B", TimeSpan.FromMinutes(1)));
        mismatch.Status.Should().Be(IdempotencyAcquireStatus.PayloadMismatch);
    }

    private async Task<decimal> GetAvailableQuantityAsync(Guid ticketTypeId)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        return await connection.ExecuteScalarAsync<decimal>(
            "SELECT available_quantity FROM ticketing.ticket_types WHERE id = @TicketTypeId",
            new { TicketTypeId = ticketTypeId });
    }
}
