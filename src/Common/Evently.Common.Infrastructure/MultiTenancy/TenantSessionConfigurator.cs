using System.Data;
using System.Data.Common;

namespace Evently.Common.Infrastructure.MultiTenancy;

internal static class TenantSessionConfigurator
{
    internal const string TenantSettingName = "app.current_tenant";
    internal const string TenantParameterName = "@tenantId";
    internal const string SetTenantCommandText = "SELECT set_config('app.current_tenant', @tenantId, false);";

    internal static void ApplyTenant(DbConnection connection, string? tenantId)
    {
        ArgumentNullException.ThrowIfNull(connection);

        using DbCommand command = connection.CreateCommand();
        ConfigureSetTenantCommand(command, tenantId);
        command.ExecuteNonQuery();
    }

    internal static async Task ApplyTenantAsync(
        DbConnection connection,
        string? tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using DbCommand command = connection.CreateCommand();
        ConfigureSetTenantCommand(command, tenantId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void ConfigureSetTenantCommand(DbCommand command, string? tenantId)
    {
        command.CommandText = SetTenantCommandText;

        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = TenantParameterName;
        parameter.DbType = DbType.String;
        parameter.Value = string.IsNullOrWhiteSpace(tenantId) ? string.Empty : tenantId.Trim();

        command.Parameters.Add(parameter);
    }
}
