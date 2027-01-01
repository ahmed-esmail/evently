using Evently.Common.Application.Idempotency;
using Evently.Common.Domain;
using Evently.Common.Presentation.Endpoints;
using Evently.Common.Presentation.Filters;
using Evently.Common.Presentation.Results;
using Evently.Modules.Ticketing.Application.Abstractions.Authentication;
using Evently.Modules.Ticketing.Application.Reservations;
using Evently.Modules.Ticketing.Application.Reservations.CreateReservation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Evently.Modules.Ticketing.Presentation.Reservations;

internal sealed class CreateReservation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("reservations", async (
            ICustomerContext customerContext,
            IIdempotencyContext idempotencyContext,
            ISender sender) =>
        {
            Result<ReservationResponse> result = await sender.Send(
                new CreateReservationCommand(customerContext.CustomerId, idempotencyContext.IdempotencyKey));

            return result.Match(
                reservation => Results.Created($"/reservations/{reservation.Id}", reservation),
                ApiResults.Problem);
        })
        .RequireAuthorization(Permissions.CreateOrder)
        .WithIdempotency()
        .WithTags(Tags.Reservations);
    }
}
