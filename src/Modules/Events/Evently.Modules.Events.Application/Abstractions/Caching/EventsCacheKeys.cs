namespace Evently.Modules.Events.Application.Abstractions.Caching;

internal static class EventsCacheKeys
{
    internal const string Categories = "events:categories:all";

    internal static string Event(Guid eventId) => $"events:event:{eventId:N}";
}
