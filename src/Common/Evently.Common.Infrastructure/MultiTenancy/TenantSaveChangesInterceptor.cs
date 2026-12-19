using Evently.Common.Application.MultiTenancy;
using Evently.Common.Domain.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace Evently.Common.Infrastructure.MultiTenancy;

public sealed class TenantSaveChangesInterceptor(
    ITenantContext tenantContext,
    IOptions<TenantOptions> options)
    : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (options.Value.Enabled && eventData.Context is not null)
        {
            ApplyTenantRules(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (options.Value.Enabled && eventData.Context is not null)
        {
            ApplyTenantRules(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    internal void ApplyTenantRules(DbContext context)
    {
        string? activeTenantId = tenantContext.TenantId;

        foreach (EntityEntry<ITenantScoped> entry in context.ChangeTracker.Entries<ITenantScoped>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    HandleAddedEntity(entry, activeTenantId);
                    break;

                case EntityState.Modified:
                    HandleModifiedEntity(entry, activeTenantId);
                    break;

                case EntityState.Deleted:
                    HandleDeletedEntity(entry, activeTenantId);
                    break;

                default:
                    break;
            }
        }
    }

    private static void HandleAddedEntity(EntityEntry<ITenantScoped> entry, string? activeTenantId)
    {
        PropertyEntry tenantProperty = entry.Property(nameof(ITenantScoped.TenantId));
        string? entityTenantId = tenantProperty.CurrentValue as string ?? entry.Entity.TenantId;

        if (string.IsNullOrWhiteSpace(entityTenantId))
        {
            if (string.IsNullOrWhiteSpace(activeTenantId))
            {
                throw new InvalidOperationException(
                    $"Cannot save tenant-scoped entity '{entry.Metadata.ClrType.Name}' without an active tenant context.");
            }

            tenantProperty.CurrentValue = activeTenantId;
            return;
        }

        if (!string.IsNullOrWhiteSpace(activeTenantId) &&
            !string.Equals(entityTenantId, activeTenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cross-tenant insert blocked for entity '{entry.Metadata.ClrType.Name}': " +
                $"entity belongs to tenant '{entityTenantId}', but active tenant is '{activeTenantId}'.");
        }
    }

    private static void HandleModifiedEntity(EntityEntry<ITenantScoped> entry, string? activeTenantId)
    {
        PropertyEntry tenantProperty = entry.Property(nameof(ITenantScoped.TenantId));
        string? originalTenantId = tenantProperty.OriginalValue as string;
        string? currentTenantId = tenantProperty.CurrentValue as string ?? entry.Entity.TenantId;

        if (!string.IsNullOrWhiteSpace(originalTenantId) &&
            !string.Equals(originalTenantId, currentTenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cannot reassign TenantId on entity '{entry.Metadata.ClrType.Name}' " +
                $"from '{originalTenantId}' to '{currentTenantId}'.");
        }

        if (string.IsNullOrWhiteSpace(currentTenantId))
        {
            throw new InvalidOperationException(
                $"Cannot modify tenant-scoped entity '{entry.Metadata.ClrType.Name}' with an empty TenantId.");
        }

        if (!string.IsNullOrWhiteSpace(activeTenantId) &&
            !string.Equals(currentTenantId, activeTenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cross-tenant modification blocked for entity '{entry.Metadata.ClrType.Name}': " +
                $"entity belongs to tenant '{currentTenantId}', but active tenant is '{activeTenantId}'.");
        }

        tenantProperty.IsModified = false;
    }

    private static void HandleDeletedEntity(EntityEntry<ITenantScoped> entry, string? activeTenantId)
    {
        PropertyEntry tenantProperty = entry.Property(nameof(ITenantScoped.TenantId));
        string? entityTenantId = tenantProperty.OriginalValue as string ?? entry.Entity.TenantId;

        if (!string.IsNullOrWhiteSpace(activeTenantId) &&
            !string.Equals(entityTenantId, activeTenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cross-tenant deletion blocked for entity '{entry.Metadata.ClrType.Name}': " +
                $"entity belongs to tenant '{entityTenantId}', but active tenant is '{activeTenantId}'.");
        }
    }
}
