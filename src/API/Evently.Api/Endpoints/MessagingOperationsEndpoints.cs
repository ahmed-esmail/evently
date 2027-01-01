using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Common.Presentation.Results;

namespace Evently.Api.Endpoints;

internal static class MessagingOperationsEndpoints
{
    private const string ManageOperationsPermission = "operations:messaging";
    private const string OperationsTag = "Operations";

    public static IEndpointRouteBuilder MapMessagingOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("operations/messaging/backlog", async (
            IMessagingOperationsService operationsService,
            CancellationToken cancellationToken) =>
        {
            IReadOnlyCollection<QueueBacklogSnapshot> backlog =
                await operationsService.GetBacklogAsync(cancellationToken);

            return Results.Ok(backlog);
        })
        .RequireAuthorization(ManageOperationsPermission)
        .WithTags(OperationsTag);

        app.MapGet("operations/messaging/dead-letters", async (
            IMessagingOperationsService operationsService,
            string? module = null,
            string? direction = null,
            int limit = 50,
            int offset = 0,
            CancellationToken cancellationToken = default) =>
        {
            IReadOnlyCollection<DeadLetterMessage> messages = await operationsService.GetDeadLettersAsync(
                module,
                direction,
                limit,
                offset,
                cancellationToken);

            return Results.Ok(messages);
        })
        .RequireAuthorization(ManageOperationsPermission)
        .WithTags(OperationsTag);

        app.MapPost("operations/messaging/dead-letters/{module}/{direction}/{id:guid}/replay", async (
            string module,
            string direction,
            Guid id,
            IMessagingOperationsService operationsService,
            CancellationToken cancellationToken) =>
        {
            Result result = await operationsService.ReplayDeadLetterAsync(
                module,
                direction,
                id,
                cancellationToken);

            return result.Match(() => Results.NoContent(), ApiResults.Problem);
        })
        .RequireAuthorization(ManageOperationsPermission)
        .WithTags(OperationsTag);

        app.MapPost("operations/messaging/dead-letters/{module}/{direction}/{id:guid}/resolve", async (
            string module,
            string direction,
            Guid id,
            ResolveDeadLetterRequest? request,
            IMessagingOperationsService operationsService,
            CancellationToken cancellationToken) =>
        {
            Result result = await operationsService.ResolveDeadLetterAsync(
                module,
                direction,
                id,
                request?.Note,
                cancellationToken);

            return result.Match(() => Results.NoContent(), ApiResults.Problem);
        })
        .RequireAuthorization(ManageOperationsPermission)
        .WithTags(OperationsTag);

        return app;
    }

    internal sealed record ResolveDeadLetterRequest(string? Note);
}
