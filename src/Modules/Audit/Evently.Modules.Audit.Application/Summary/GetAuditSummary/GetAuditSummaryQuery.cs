using Evently.Common.Application.Messaging;

namespace Evently.Modules.Audit.Application.Summary.GetAuditSummary;

public sealed record GetAuditSummaryQuery : IQuery<AuditSummaryResponse>;
