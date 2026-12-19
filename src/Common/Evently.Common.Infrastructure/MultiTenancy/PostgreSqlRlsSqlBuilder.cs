using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Evently.Common.Infrastructure.MultiTenancy;

public static partial class PostgreSqlRlsSqlBuilder
{
    public const string DefaultTenantColumn = "tenant_id";
    public const string DefaultTenantSettingName = TenantSessionConfigurator.TenantSettingName;

    public static string BuildAddTenantColumnSql(
        string schema,
        string table,
        string tenantColumn = DefaultTenantColumn,
        string defaultTenantId = "default")
    {
        ValidateIdentifier(schema, nameof(schema));
        ValidateIdentifier(table, nameof(table));
        ValidateIdentifier(tenantColumn, nameof(tenantColumn));
        ValidateTenantLiteral(defaultTenantId, nameof(defaultTenantId));

        string indexName = $"ix_{table}_{tenantColumn}";
        ValidateIdentifier(indexName, nameof(table));

        var sql = new StringBuilder();
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"ALTER TABLE \"{schema}\".\"{table}\" ADD COLUMN IF NOT EXISTS \"{tenantColumn}\" varchar(128) NOT NULL DEFAULT '{defaultTenantId}';");
        sql.Append(
            CultureInfo.InvariantCulture,
            $"CREATE INDEX IF NOT EXISTS \"{indexName}\" ON \"{schema}\".\"{table}\" (\"{tenantColumn}\");");

        return sql.ToString();
    }

    public static string BuildEnableRlsSql(
        string schema,
        string table,
        string tenantColumn = DefaultTenantColumn,
        string? policyName = null,
        string settingName = DefaultTenantSettingName)
    {
        ValidateIdentifier(schema, nameof(schema));
        ValidateIdentifier(table, nameof(table));
        ValidateIdentifier(tenantColumn, nameof(tenantColumn));
        ValidateSettingName(settingName, nameof(settingName));

        string resolvedPolicyName = policyName ?? $"{table}_tenant_isolation_policy";
        ValidateIdentifier(resolvedPolicyName, nameof(policyName));

        var sql = new StringBuilder();
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"ALTER TABLE \"{schema}\".\"{table}\" ENABLE ROW LEVEL SECURITY;");
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"ALTER TABLE \"{schema}\".\"{table}\" FORCE ROW LEVEL SECURITY;");
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"DROP POLICY IF EXISTS \"{resolvedPolicyName}\" ON \"{schema}\".\"{table}\";");
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"CREATE POLICY \"{resolvedPolicyName}\" ON \"{schema}\".\"{table}\"");
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"    USING (\"{tenantColumn}\" = NULLIF(current_setting('{settingName}', true), ''))");
        sql.Append(
            CultureInfo.InvariantCulture,
            $"    WITH CHECK (\"{tenantColumn}\" = NULLIF(current_setting('{settingName}', true), ''));");

        return sql.ToString();
    }

    public static string BuildDisableRlsSql(
        string schema,
        string table,
        string? policyName = null)
    {
        ValidateIdentifier(schema, nameof(schema));
        ValidateIdentifier(table, nameof(table));

        string resolvedPolicyName = policyName ?? $"{table}_tenant_isolation_policy";
        ValidateIdentifier(resolvedPolicyName, nameof(policyName));

        var sql = new StringBuilder();
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"DROP POLICY IF EXISTS \"{resolvedPolicyName}\" ON \"{schema}\".\"{table}\";");
        sql.AppendLine(
            CultureInfo.InvariantCulture,
            $"ALTER TABLE \"{schema}\".\"{table}\" NO FORCE ROW LEVEL SECURITY;");
        sql.Append(
            CultureInfo.InvariantCulture,
            $"ALTER TABLE \"{schema}\".\"{table}\" DISABLE ROW LEVEL SECURITY;");

        return sql.ToString();
    }

    private static void ValidateIdentifier(string value, string paramName)
    {
        ThrowIfNullOrWhiteSpace(value, paramName);

        if (!IdentifierRegex().IsMatch(value))
        {
            throw new ArgumentException(
                $"Invalid PostgreSQL identifier '{value}'. Only lowercase ASCII letters, digits, and underscores starting with a letter or underscore (max 63 chars) are allowed.",
                paramName);
        }
    }

    private static void ValidateSettingName(string value, string paramName)
    {
        ThrowIfNullOrWhiteSpace(value, paramName);

        if (!SettingNameRegex().IsMatch(value))
        {
            throw new ArgumentException(
                $"Invalid PostgreSQL custom setting name '{value}'. Expected '<prefix>.<name>' using lowercase ASCII identifiers.",
                paramName);
        }
    }

    private static void ValidateTenantLiteral(string value, string paramName)
    {
        ThrowIfNullOrWhiteSpace(value, paramName);

        if (!TenantLiteralRegex().IsMatch(value))
        {
            throw new ArgumentException(
                $"Invalid default tenant literal '{value}'. Only ASCII alphanumeric characters, '.', '-', and '_' are allowed.",
                paramName);
        }
    }

    private static void ThrowIfNullOrWhiteSpace(string value, string paramName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(paramName);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The value cannot be an empty string or composed entirely of whitespace.", paramName);
        }
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"^[a-z_][a-z0-9_]{0,30}\.[a-z_][a-z0-9_]{0,30}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SettingNameRegex();

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TenantLiteralRegex();
}
