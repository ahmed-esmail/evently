namespace Evently.Modules.Audit.Application.Projections.RebuildAuditProjections;

public sealed record RebuildAuditProjectionsResponse(
    long EventsReplayed,
    long EntitiesProjected,
    DateTime RebuiltOnUtc);
