using Evently.Common.Application.Messaging;

namespace Evently.Modules.Ticketing.Application.Payments.ReconcilePayments;

public sealed record ReconcilePaymentsCommand(int BatchSize = 50) : ICommand<int>;
