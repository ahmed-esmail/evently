using FluentValidation;

namespace Evently.Modules.Ticketing.Application.Reservations.ReleaseReservation;

internal sealed class ReleaseReservationCommandValidator : AbstractValidator<ReleaseReservationCommand>
{
    public ReleaseReservationCommandValidator()
    {
        RuleFor(c => c.ReservationId).NotEmpty();
        RuleFor(c => c.CustomerId).NotEmpty();
    }
}
