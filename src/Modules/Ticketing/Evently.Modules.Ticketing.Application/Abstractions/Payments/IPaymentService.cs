using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Abstractions.Payments;

public interface IPaymentService
{
    Task<PaymentResponse> ChargeAsync(Money total);

    Task RefundAsync(PaymentTransactionId transactionId, decimal amount);
}
