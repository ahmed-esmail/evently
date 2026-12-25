using Evently.Common.Domain;

namespace Evently.Modules.Events.Domain.Events;

public sealed record EventPeriod
{
    private EventPeriod(DateTime startsAtUtc, DateTime? endsAtUtc)
    {
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
    }

    public DateTime StartsAtUtc { get; }

    public DateTime? EndsAtUtc { get; }

    public static Result<EventPeriod> Create(DateTime startsAtUtc, DateTime? endsAtUtc)
    {
        if (endsAtUtc <= startsAtUtc)
        {
            return Result.Failure<EventPeriod>(EventErrors.EndDatePrecedesStartDate);
        }

        return new EventPeriod(startsAtUtc, endsAtUtc);
    }
}
