using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentEventRefundConfiguration : IEntityTypeConfiguration<PaymentEventRefund>
{
    public void Configure(EntityTypeBuilder<PaymentEventRefund> builder)
    {
        builder.HasKey(r => new { r.PaymentId, r.EventId });

        builder.Property(r => r.PaymentId).ValueGeneratedNever();
        builder.Property(r => r.EventId).ValueGeneratedNever();

        builder.HasOne<Event>().WithMany().HasForeignKey(r => r.EventId);

        builder.HasIndex(r => r.EventId);
    }
}
