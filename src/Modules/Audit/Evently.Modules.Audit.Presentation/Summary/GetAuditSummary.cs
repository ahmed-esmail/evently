using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Audit.Application.Summary.GetAuditSummary;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Audit.Presentation.Summary;

internal sealed class GetAuditSummary : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("audit/summary", async (ISender sender) =>
        {
            Result<AuditSummaryResponse> result = await sender.Send(new GetAuditSummaryQuery());

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.ReadAudit)
        .WithTags(Tags.Audit);
    }
}
