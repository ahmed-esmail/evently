using Evently.Common.Application.Messaging;

namespace Evently.Modules.Audit.Application.Streams.GetAuditStream;

public sealed record GetAuditStreamQuery(string StreamId, long? FromVersion = null) : IQuery<AuditStreamResponse>;
