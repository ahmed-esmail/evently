using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Payments;

namespace Evently.Modules.Ticketing.Application.Abstractions.Payments;

public sealed record PaymentResponse(PaymentTransactionId TransactionId, Money Charged);
