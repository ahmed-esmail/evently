using FluentValidation;

namespace Evently.Modules.Ticketing.Application.Carts.AddItemToCart;

internal sealed class AddItemToCartCommandValidator : AbstractValidator<AddItemToCartCommand>
{
    public AddItemToCartCommandValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.TicketTypeId).NotEmpty();
        RuleFor(c => c.Quantity)
            .GreaterThan(decimal.Zero)
            .Must(quantity => decimal.Truncate(quantity) == quantity)
            .WithMessage("Ticket quantity must be a whole number.");
    }
}
