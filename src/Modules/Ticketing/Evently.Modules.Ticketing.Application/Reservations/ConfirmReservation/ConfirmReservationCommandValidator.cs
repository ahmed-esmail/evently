using FluentValidation;

namespace Evently.Modules.Ticketing.Application.Reservations.ConfirmReservation;

internal sealed class ConfirmReservationCommandValidator : AbstractValidator<ConfirmReservationCommand>
{
    public ConfirmReservationCommandValidator()
    {
        RuleFor(c => c.ReservationId).NotEmpty();
        RuleFor(c => c.CustomerId).NotEmpty();
    }
}
