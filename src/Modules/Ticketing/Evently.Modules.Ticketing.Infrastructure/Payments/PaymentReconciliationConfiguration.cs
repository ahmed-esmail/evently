using Evently.Modules.Ticketing.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentReconciliationConfiguration : IEntityTypeConfiguration<PaymentReconciliation>
{
    public void Configure(EntityTypeBuilder<PaymentReconciliation> builder)
    {
        builder.ToTable("payment_reconciliations");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Currency).HasMaxLength(3);

        builder.Property(r => r.Reason).HasMaxLength(500);

        builder.Property(r => r.LastError).HasMaxLength(1000);

        builder.HasIndex(r => new { r.Status, r.CreatedAtUtc });

        builder.HasIndex(r => r.TransactionId).IsUnique();
    }
}
