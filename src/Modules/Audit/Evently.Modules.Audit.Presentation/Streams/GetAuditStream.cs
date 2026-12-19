using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Audit.Application.Streams.GetAuditStream;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Audit.Presentation.Streams;

internal sealed class GetAuditStream : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("audit/streams/{streamId}", async (string streamId, long? fromVersion, ISender sender) =>
        {
            Result<AuditStreamResponse> result = await sender.Send(
                new GetAuditStreamQuery(streamId, fromVersion));

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.ReadAudit)
        .WithTags(Tags.Audit);
    }
}
