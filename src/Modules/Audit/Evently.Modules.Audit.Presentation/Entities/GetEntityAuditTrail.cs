using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Audit.Application.Entities.GetEntityAuditTrail;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Audit.Presentation.Entities;

internal sealed class GetEntityAuditTrail : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("audit/entities/{entityType}/{entityId}", async (
            string entityType,
            string entityId,
            ISender sender) =>
        {
            Result<EntityAuditTrailResponse> result = await sender.Send(
                new GetEntityAuditTrailQuery(entityType, entityId));

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.ReadAudit)
        .WithTags(Tags.Audit);
    }
}
