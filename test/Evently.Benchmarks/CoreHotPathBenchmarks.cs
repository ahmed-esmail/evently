using BenchmarkDotNet.Attributes;
using Evently.Common.Application.Pagination;
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Infrastructure.Serialization;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Users.IntegrationEvents;
using Newtonsoft.Json;

namespace Evently.Benchmarks;

[MemoryDiagnoser]
public class CoreHotPathBenchmarks
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private Customer _customer = null!;
    private TicketType _ticketType = null!;
    private UserRegisteredIntegrationEvent _integrationEvent = null!;
    private string _serializedEvent = string.Empty;
    private string _encodedCursor = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _customer = Customer.Create(Guid.NewGuid(), "bench@example.com", "Bench", "User");
        _ticketType = TicketType.Create(Guid.NewGuid(), Guid.NewGuid(), "VIP", 125.50m, "USD", 10_000m).Value;
        _integrationEvent = new UserRegisteredIntegrationEvent(
            Guid.NewGuid(),
            Now,
            Guid.NewGuid(),
            "bench@example.com",
            "Bench",
            "User");
        _serializedEvent = JsonConvert.SerializeObject(_integrationEvent, SerializerSettings.Instance);
        _encodedCursor = new CursorToken(Now, Guid.NewGuid()).Encode();
    }

    [Benchmark]
    public bool ReservationAndOrderLifecycle()
    {
        TicketQuantity qty = TicketQuantity.Create(2m).Value;
        TicketReservation reservation = TicketReservation.Create(_customer, Now, Now.AddMinutes(10)).Value;
        reservation.AddItem(_ticketType, qty);
        Money total = reservation.BeginPayment(Now.AddMinutes(1)).Value;

        var order = Order.Create(_customer, Now);
        order.AddItem(_ticketType, qty);
        order.BeginPayment();
        order.MarkAsPaid(total);

        reservation.RecordExternalPayment(new PaymentTransactionId(Guid.NewGuid()));
        return reservation.Confirm(order.Id, Now.AddMinutes(1)).IsSuccess;
    }

    [Benchmark]
    public object? IntegrationEventJsonRoundTrip()
    {
        string json = JsonConvert.SerializeObject(_integrationEvent, SerializerSettings.Instance);
        return JsonConvert.DeserializeObject(json, SerializerSettings.Instance);
    }

    [Benchmark]
    public object? IntegrationEventJsonDeserializeOnly()
    {
        return JsonConvert.DeserializeObject(_serializedEvent, SerializerSettings.Instance);
    }

    [Benchmark]
    public TimeSpan OutboxExponentialBackoffComputation()
    {
        return MessageRetryPolicy.ComputeBackoffDelay(
            attempt: 2,
            baseDelay: TimeSpan.FromSeconds(5),
            maxDelay: TimeSpan.FromMinutes(5),
            jitterSample: 0.5);
    }

    [Benchmark]
    public bool CursorTokenRoundTrip()
    {
        string token = new CursorToken(Now, _customer.Id).Encode();
        return CursorToken.TryDecode(token, out _);
    }

    [Benchmark]
    public bool CursorTokenDecodeOnly()
    {
        return CursorToken.TryDecode(_encodedCursor, out _);
    }
}
