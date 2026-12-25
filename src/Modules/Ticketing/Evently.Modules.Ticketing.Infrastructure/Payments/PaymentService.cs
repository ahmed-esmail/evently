using Evently.Modules.Ticketing.Application.Abstractions.Payments;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentService : IPaymentService
{
    public Task<PaymentResponse> ChargeAsync(Money total)
    {
        return Task.FromResult(new PaymentResponse(new PaymentTransactionId(Guid.NewGuid()), total));
    }

    public Task RefundAsync(PaymentTransactionId transactionId, decimal amount)
    {
        return Task.CompletedTask;
    }
}
