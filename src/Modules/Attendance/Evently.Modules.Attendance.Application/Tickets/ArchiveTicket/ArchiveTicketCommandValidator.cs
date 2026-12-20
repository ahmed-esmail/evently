using FluentValidation;

namespace Evently.Modules.Attendance.Application.Tickets.ArchiveTicket;

internal sealed class ArchiveTicketCommandValidator : AbstractValidator<ArchiveTicketCommand>
{
    public ArchiveTicketCommandValidator()
    {
        RuleFor(c => c.TicketId).NotEmpty();
    }
}
