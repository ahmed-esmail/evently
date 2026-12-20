using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Orders.GetOrder;

public sealed record GetOrderQuery(Guid OrderId, Guid? CustomerId = null) : IQuery<OrderResponse>;
