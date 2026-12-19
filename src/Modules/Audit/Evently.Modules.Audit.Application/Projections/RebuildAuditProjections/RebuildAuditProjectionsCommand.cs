using Evently.Common.Application.Messaging;

namespace Evently.Modules.Audit.Application.Projections.RebuildAuditProjections;

public sealed record RebuildAuditProjectionsCommand : ICommand<RebuildAuditProjectionsResponse>;
