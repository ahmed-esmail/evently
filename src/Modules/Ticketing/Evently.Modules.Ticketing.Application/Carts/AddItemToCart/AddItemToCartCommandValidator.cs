using Evently.Modules.Ticketing.Domain;
using FluentValidation;

namespace Evently.Modules.Ticketing.Application.Carts.AddItemToCart;

internal sealed class AddItemToCartCommandValidator : AbstractValidator<AddItemToCartCommand>
{
    public AddItemToCartCommandValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.TicketTypeId).NotEmpty();
        RuleFor(c => c.Quantity)
            .Must(quantity => TicketQuantity.Create(quantity).IsSuccess)
            .WithMessage("Ticket quantity must be a positive whole number within the supported range.");
    }
}
