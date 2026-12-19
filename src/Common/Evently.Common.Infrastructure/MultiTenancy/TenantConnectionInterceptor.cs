using System.Data.Common;
using Evently.Common.Application.MultiTenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace Evently.Common.Infrastructure.MultiTenancy;

public sealed class TenantConnectionInterceptor(
    ITenantContext tenantContext,
    IOptions<TenantOptions> options)
    : DbConnectionInterceptor
{
    public override void ConnectionOpened(
        DbConnection connection,
        ConnectionEndEventData eventData)
    {
        if (options.Value.Enabled)
        {
            TenantSessionConfigurator.ApplyTenant(connection, tenantContext.TenantId);
        }

        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (options.Value.Enabled)
        {
            await TenantSessionConfigurator.ApplyTenantAsync(
                connection,
                tenantContext.TenantId,
                cancellationToken);
        }

        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}
