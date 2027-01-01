using Evently.Common.Domain;

namespace Evently.Common.Application.Messaging;

public sealed record QueueBacklogSnapshot(
    string Module,
    string Direction,
    long PendingCount,
    long DeadLetterCount,
    double OldestUnprocessedAgeSeconds);

public sealed record DeadLetterMessage(
    string Module,
    string Direction,
    Guid Id,
    string Type,
    string Content,
    DateTime OccurredOnUtc,
    DateTime ProcessedOnUtc,
    string Error);

public interface IMessagingOperationsService
{
    Task<IReadOnlyCollection<QueueBacklogSnapshot>> GetBacklogAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<DeadLetterMessage>> GetDeadLettersAsync(
        string? module = null,
        string? direction = null,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default);

    Task<Result> ReplayDeadLetterAsync(
        string module,
        string direction,
        Guid messageId,
        CancellationToken cancellationToken = default);

    Task<Result> ResolveDeadLetterAsync(
        string module,
        string direction,
        Guid messageId,
        string? resolutionNote = null,
        CancellationToken cancellationToken = default);
}
