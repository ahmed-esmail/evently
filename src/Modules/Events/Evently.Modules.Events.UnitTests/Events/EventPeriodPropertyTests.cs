using Evently.Common.Domain;
using Evently.Modules.Events.Domain.Events;
using FsCheck.Xunit;

namespace Evently.Modules.Events.UnitTests.Events;

public sealed class EventPeriodPropertyTests
{
    [Property(MaxTest = 200)]
    public bool Create_ShouldSucceedIfAndOnlyIfEndsAtIsNullOrStrictlyAfterStartsAt(
        int startOffsetMinutes,
        int? durationMinutes)
    {
        DateTime startsAt = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            .AddMinutes(Math.Clamp(startOffsetMinutes, -100_000, 100_000));

        DateTime? endsAt = durationMinutes.HasValue
            ? startsAt.AddMinutes(Math.Clamp(durationMinutes.Value, -10_000, 10_000))
            : null;

        Result<EventPeriod> result = EventPeriod.Create(startsAt, endsAt);

        bool expectedValid = !endsAt.HasValue || endsAt.Value > startsAt;
        return result.IsSuccess == expectedValid;
    }
}
