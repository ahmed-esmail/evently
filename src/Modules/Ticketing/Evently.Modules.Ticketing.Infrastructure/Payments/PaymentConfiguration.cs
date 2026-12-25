using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Ticketing.Infrastructure.Payments;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.HasKey(p => p.Id);

        builder.HasOne<Order>().WithMany().HasForeignKey(p => p.OrderId);

        builder.HasMany(p => p.EventRefunds)
            .WithOne()
            .HasForeignKey(r => r.PaymentId);

        builder.Navigation(p => p.EventRefunds)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(p => p.TransactionId).IsUnique();
    }
}
