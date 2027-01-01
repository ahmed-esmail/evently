using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Evently.Modules.Ticketing.Infrastructure.Reservations;

internal sealed class TicketReservationItemConfiguration : IEntityTypeConfiguration<TicketReservationItem>
{
    public void Configure(EntityTypeBuilder<TicketReservationItem> builder)
    {
        builder.ToTable("ticket_reservation_items");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Currency).HasMaxLength(3);

        builder.HasOne<Event>().WithMany().HasForeignKey(i => i.EventId);

        builder.HasOne<TicketType>().WithMany().HasForeignKey(i => i.TicketTypeId);

        builder.HasIndex(i => i.ReservationId);
    }
}
