using Evently.Modules.Ticketing.Domain.Reservations;

namespace Evently.Modules.Ticketing.Application.Reservations;

public sealed record ReservationResponse(
    Guid Id,
    Guid CustomerId,
    Guid? OrderId,
    ReservationStatus Status,
    decimal TotalPrice,
    string Currency,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? ConfirmedAtUtc,
    DateTime? ReleasedAtUtc,
    string? FailureReason,
    IReadOnlyCollection<ReservationItemResponse> Items);

public sealed record ReservationItemResponse(
    Guid Id,
    Guid EventId,
    Guid TicketTypeId,
    decimal Quantity,
    decimal UnitPrice,
    decimal Price,
    string Currency);
