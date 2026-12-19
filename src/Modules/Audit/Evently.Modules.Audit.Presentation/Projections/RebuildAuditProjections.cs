using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Audit.Application.Projections.RebuildAuditProjections;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Audit.Presentation.Projections;

internal sealed class RebuildAuditProjections : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("audit/projections/rebuild", async (ISender sender) =>
        {
            Result<RebuildAuditProjectionsResponse> result = await sender.Send(
                new RebuildAuditProjectionsCommand());

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.RebuildAuditProjections)
        .WithTags(Tags.Audit);
    }
}
