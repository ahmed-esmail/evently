namespace Evently.Modules.Ticketing.Domain.Payments;

public sealed record EventPayment(Payment Payment, decimal EventOrderAmount);
