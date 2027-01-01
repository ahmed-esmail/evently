using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Ticketing.Infrastructure.Reservations;

internal sealed class TicketReservationConfiguration : IEntityTypeConfiguration<TicketReservation>
{
    public void Configure(EntityTypeBuilder<TicketReservation> builder)
    {
        builder.ToTable("ticket_reservations");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Currency).HasMaxLength(3);

        builder.Property(r => r.FailureReason).HasMaxLength(500);

        builder.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId);

        builder.HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => i.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(r => r.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(r => new { r.Status, r.ExpiresAtUtc });

        builder.HasIndex(r => new { r.CustomerId, r.CreatedAtUtc });

        builder.HasIndex(r => new { r.CustomerId, r.IdempotencyKey })
            .IsUnique()
            .HasFilter("idempotency_key IS NOT NULL");
    }
}
