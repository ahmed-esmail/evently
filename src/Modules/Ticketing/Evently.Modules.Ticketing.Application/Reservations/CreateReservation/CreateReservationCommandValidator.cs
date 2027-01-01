using FluentValidation;

namespace Evently.Modules.Ticketing.Application.Reservations.CreateReservation;

internal sealed class CreateReservationCommandValidator : AbstractValidator<CreateReservationCommand>
{
    public CreateReservationCommandValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
    }
}
