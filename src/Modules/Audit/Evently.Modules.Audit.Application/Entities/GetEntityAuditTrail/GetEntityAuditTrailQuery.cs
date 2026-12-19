using Evently.Common.Application.Messaging;

namespace Evently.Modules.Audit.Application.Entities.GetEntityAuditTrail;

public sealed record GetEntityAuditTrailQuery(string EntityType, string EntityId)
    : IQuery<EntityAuditTrailResponse>;
