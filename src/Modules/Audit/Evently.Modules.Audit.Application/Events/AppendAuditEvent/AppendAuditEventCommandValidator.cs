using Evently.Modules.Audit.Domain.Streams;
using FluentValidation;

namespace Evently.Modules.Audit.Application.Events.AppendAuditEvent;

internal sealed class AppendAuditEventCommandValidator : AbstractValidator<AppendAuditEventCommand>
{
    public AppendAuditEventCommandValidator()
    {
        RuleFor(c => c.StreamId)
            .NotEmpty()
            .MaximumLength(250);

        RuleFor(c => c.EventType)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(c => c.EntityType)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(c => c.EntityId)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(c => c.SourceModule)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(c => c.Payload)
            .NotEmpty();

        RuleFor(c => c.ActorId)
            .MaximumLength(200)
            .When(c => c.ActorId is not null);

        RuleFor(c => c.ExpectedVersion)
            .GreaterThanOrEqualTo(ExpectedVersion.Any);
    }
}
