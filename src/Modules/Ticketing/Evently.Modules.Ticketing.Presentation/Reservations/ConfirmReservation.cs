using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Filters;
using Evently.Common.Presentation.Results;
using Evently.Modules.Ticketing.Application.Abstractions.Authentication;
using Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Ticketing.Presentation.Reservations;

internal sealed class ConfirmReservation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("reservations/{id:guid}/confirm", async (
            Guid id,
            ICustomerContext customerContext,
            ISender sender) =>
        {
            Result<Guid> result = await sender.Send(
                new ConfirmReservationCommand(id, customerContext.CustomerId));

            return result.Match(
                orderId => Results.Ok(new { OrderId = orderId }),
                ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.CreateOrder)
        .WithIdempotency()
        .WithTags(Tags.Reservations);
    }
}
