using Evently.Common.Application.Data;
using Evently.Common.Infrastructure.Data;
using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Outbox;
using Evently.Modules.Ticketing.Application.Abstractions.Data;
using Evently.Modules.Ticketing.Domain.Customers;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Domain.Payments;
using Evently.Modules.Ticketing.Domain.Reservations;
using Evently.Modules.Ticketing.Domain.Tickets;
using Evently.Modules.Ticketing.Infrastructure.Customers;
using Evently.Modules.Ticketing.Infrastructure.Events;
using Evently.Modules.Ticketing.Infrastructure.Orders;
using Evently.Modules.Ticketing.Infrastructure.Payments;
using Evently.Modules.Ticketing.Infrastructure.Reservations;
using Evently.Modules.Ticketing.Infrastructure.Tickets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Evently.Modules.Ticketing.Infrastructure.Database;

public sealed class TicketingDbContext(DbContextOptions<TicketingDbContext> options)
    : DbContext(options), IUnitOfWork
{
    internal DbSet<Customer> Customers { get; set; }

    internal DbSet<Event> Events { get; set; }

    internal DbSet<TicketType> TicketTypes { get; set; }

    internal DbSet<Order> Orders { get; set; }

    internal DbSet<OrderItem> OrderItems { get; set; }

    internal DbSet<Ticket> Tickets { get; set; }

    internal DbSet<Payment> Payments { get; set; }

    internal DbSet<PaymentEventRefund> PaymentEventRefunds { get; set; }

    internal DbSet<TicketReservation> TicketReservations { get; set; }

    internal DbSet<TicketReservationItem> TicketReservationItems { get; set; }

    internal DbSet<PaymentReconciliation> PaymentReconciliations { get; set; }

    // EF identity resolution can otherwise return pre-lock values from an earlier command in this scope.
    internal TEntity TrackLocked<TEntity>(TEntity snapshot, Guid id)
        where TEntity : class
    {
        EntityEntry<TEntity>? tracked = Set<TEntity>().Local.FindEntry(id);
        if (tracked is null)
        {
            return Attach(snapshot).Entity;
        }

        tracked.CurrentValues.SetValues(snapshot);
        tracked.OriginalValues.SetValues(snapshot);
        return tracked.Entity;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schemas.Ticketing);

        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new CustomerConfiguration());
        modelBuilder.ApplyConfiguration(new EventConfiguration());
        modelBuilder.ApplyConfiguration(new TicketTypeConfiguration());
        modelBuilder.ApplyConfiguration(new OrderConfiguration());
        modelBuilder.ApplyConfiguration(new OrderItemConfiguration());
        modelBuilder.ApplyConfiguration(new TicketConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentEventRefundConfiguration());
        modelBuilder.ApplyConfiguration(new TicketReservationConfiguration());
        modelBuilder.ApplyConfiguration(new TicketReservationItemConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentReconciliationConfiguration());
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return new UnitOfWorkTransaction(await Database.BeginTransactionAsync(cancellationToken));
    }
}
