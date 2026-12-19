using System.Data.Common;
using Evently.Common.Application.Data;
using Evently.Common.Application.MultiTenancy;
using Microsoft.Extensions.Options;

namespace Evently.Common.Infrastructure.MultiTenancy;

public sealed class TenantAwareDbConnectionFactory(
    IDbConnectionFactory innerFactory,
    ITenantContext tenantContext,
    IOptions<TenantOptions> options)
    : IDbConnectionFactory
{
    public async ValueTask<DbConnection> OpenConnectionAsync()
    {
        DbConnection connection = await innerFactory.OpenConnectionAsync();

        if (!options.Value.Enabled)
        {
            return connection;
        }

        try
        {
            await TenantSessionConfigurator.ApplyTenantAsync(connection, tenantContext.TenantId);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
