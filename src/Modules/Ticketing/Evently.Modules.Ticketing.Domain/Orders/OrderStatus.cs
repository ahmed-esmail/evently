namespace Evently.Modules.Ticketing.Domain.Orders;

public enum OrderStatus
{
    Pending = 0,
    Paid = 1,
    Refunded = 2,
    Canceled = 3,
    PaymentPending = 4,
    PaymentFailed = 5,
    Expired = 6,
    PartiallyRefunded = 7
}
