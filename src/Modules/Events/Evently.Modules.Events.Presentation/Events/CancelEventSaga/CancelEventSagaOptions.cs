namespace Evently.Modules.Events.Presentation.Events.CancelEventSaga;

public sealed class CancelEventSagaOptions
{
    public const string SectionName = "Events:CancelEventSaga";

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);
}
