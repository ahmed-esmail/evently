using Evently.Common.Domain;

namespace Evently.Modules.Audit.Domain.Streams;

public static class AuditErrors
{
    public static readonly Error InvalidStreamId = Error.Problem(
        "Audit.InvalidStreamId",
        "The stream identifier must not be empty.");

    public static readonly Error InvalidVersion = Error.Problem(
        "Audit.InvalidVersion",
        "The event version must be greater than zero.");

    public static readonly Error InvalidEventType = Error.Problem(
        "Audit.InvalidEventType",
        "The event type must not be empty.");

    public static readonly Error InvalidEntityType = Error.Problem(
        "Audit.InvalidEntityType",
        "The entity type must not be empty.");

    public static readonly Error InvalidEntityId = Error.Problem(
        "Audit.InvalidEntityId",
        "The entity identifier must not be empty.");

    public static readonly Error InvalidSourceModule = Error.Problem(
        "Audit.InvalidSourceModule",
        "The source module must not be empty.");

    public static readonly Error InvalidPayload = Error.Problem(
        "Audit.InvalidPayload",
        "The event payload must not be empty.");

    public static Error StreamNotFound(string streamId) =>
        Error.NotFound(
            "Audit.StreamNotFound",
            $"The audit stream '{streamId}' was not found.");

    public static Error EntityNotFound(string entityType, string entityId) =>
        Error.NotFound(
            "Audit.EntityNotFound",
            $"No audit trail was found for entity '{entityType}' with identifier '{entityId}'.");

    public static Error ConcurrencyConflict(string streamId, long expectedVersion, long actualVersion) =>
        Error.Conflict(
            "Audit.ConcurrencyConflict",
            $"Concurrency conflict on stream '{streamId}': expected version {expectedVersion}, but actual version is {actualVersion}.");

    public static Error InvalidExpectedVersion(long expectedVersion) =>
        Error.Problem(
            "Audit.InvalidExpectedVersion",
            $"Expected version '{expectedVersion}' is invalid. Use -1 for any version, 0 for a new stream, or a positive stream version.");

    public static Error EventAlreadyExists(Guid eventId) =>
        Error.Conflict(
            "Audit.EventAlreadyExists",
            $"The audit event with identifier '{eventId}' has already been recorded.");
}
