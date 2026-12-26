using System.Reflection;

namespace Evently.Common.Infrastructure.Messaging;

internal enum MessageDirection
{
    Inbox,
    Outbox
}

internal sealed record MessageQueue(
    string Module,
    MessageDirection Direction,
    Assembly HandlerAssembly,
    MessageStore Store)
{
    // Keep the original per-module Quartz keys when sharing the job implementation.
    public string JobName { get; } = $"Evently.Modules.{Module}.Infrastructure.{Direction}.Process{Direction}Job";
}
