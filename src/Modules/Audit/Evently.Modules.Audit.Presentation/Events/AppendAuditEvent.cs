using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Audit.Application.Events.AppendAuditEvent;
using Evently.Modules.Audit.Domain.Streams;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Audit.Presentation.Events;

internal sealed class AppendAuditEvent : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("audit/events", async (Request request, ISender sender) =>
        {
            Result<AppendAuditEventResponse> result = await sender.Send(
                new AppendAuditEventCommand(
                    request.StreamId,
                    request.EventType,
                    request.EntityType,
                    request.EntityId,
                    request.SourceModule,
                    request.Payload,
                    request.Metadata,
                    request.ActorId,
                    request.OccurredOnUtc,
                    request.ExpectedVersion ?? ExpectedVersion.Any,
                    request.EventId));

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.WriteAudit)
        .WithTags(Tags.Audit);
    }

    internal sealed class Request
    {
        public string StreamId { get; init; } = string.Empty;

        public string EventType { get; init; } = string.Empty;

        public string EntityType { get; init; } = string.Empty;

        public string EntityId { get; init; } = string.Empty;

        public string SourceModule { get; init; } = string.Empty;

        public string Payload { get; init; } = string.Empty;

        public string? Metadata { get; init; }

        public string? ActorId { get; init; }

        public DateTime? OccurredOnUtc { get; init; }

        public long? ExpectedVersion { get; init; }

        public Guid? EventId { get; init; }
    }
}
