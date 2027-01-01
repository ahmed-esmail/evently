using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Results;
using Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;
using Evently.Modules.Ticketing.Domain.Payments;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Ticketing.Presentation.Payments;

internal sealed class GetPaymentReconciliations : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("operations/payments/reconciliations", async (
            ISender sender,
            PaymentReconciliationStatus? status = null,
            int limit = 50,
            int offset = 0) =>
        {
            Result<IReadOnlyCollection<PaymentReconciliationResponse>> result = await sender.Send(
                new GetPaymentReconciliationsQuery(status, limit, offset));

            return result.Match(Results.Ok, ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.ManageOperations)
        .WithTags(Tags.Operations);
    }
}
