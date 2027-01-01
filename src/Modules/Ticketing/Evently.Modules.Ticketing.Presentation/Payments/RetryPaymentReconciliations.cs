using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Ticketing.Presentation.Payments;

internal sealed class RetryPaymentReconciliations : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("operations/payments/reconciliations/retry", async (
            ISender sender,
            int batchSize = 50) =>
        {
            Result<int> result = await sender.Send(new ReconcilePaymentsCommand(batchSize));

            return result.Match(
                reconciledCount => Results.Ok(new { ReconciledCount = reconciledCount }),
                ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.ManageOperations)
        .WithTags(Tags.Operations);
    }
}
