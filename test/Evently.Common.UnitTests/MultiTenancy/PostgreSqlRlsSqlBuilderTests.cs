using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class PostgreSqlRlsSqlBuilderTests
{
    [Fact]
    public void BuildEnableRlsSql_ShouldGenerateEnableForceAndFailClosedPolicy()
    {
        string sql = PostgreSqlRlsSqlBuilder.BuildEnableRlsSql("events", "events");

        sql.Should().Contain("ALTER TABLE \"events\".\"events\" ENABLE ROW LEVEL SECURITY;");
        sql.Should().Contain("ALTER TABLE \"events\".\"events\" FORCE ROW LEVEL SECURITY;");
        sql.Should().Contain("DROP POLICY IF EXISTS \"events_tenant_isolation_policy\" ON \"events\".\"events\";");
        sql.Should().Contain("CREATE POLICY \"events_tenant_isolation_policy\" ON \"events\".\"events\"");
        sql.Should().Contain("USING (\"tenant_id\" = NULLIF(current_setting('app.current_tenant', true), ''))");
        sql.Should().Contain("WITH CHECK (\"tenant_id\" = NULLIF(current_setting('app.current_tenant', true), ''));");
    }

    [Fact]
    public void BuildEnableRlsSql_ShouldSupportCustomColumnPolicyAndSettingName()
    {
        string sql = PostgreSqlRlsSqlBuilder.BuildEnableRlsSql(
            "ticketing",
            "orders",
            tenantColumn: "org_id",
            policyName: "orders_org_rls",
            settingName: "evently.tenant_id");

        sql.Should().Contain("CREATE POLICY \"orders_org_rls\" ON \"ticketing\".\"orders\"");
        sql.Should().Contain("USING (\"org_id\" = NULLIF(current_setting('evently.tenant_id', true), ''))");
    }

    [Fact]
    public void BuildAddTenantColumnSql_ShouldGenerateColumnAndIndexDdl()
    {
        string sql = PostgreSqlRlsSqlBuilder.BuildAddTenantColumnSql("users", "users", defaultTenantId: "acme");

        sql.Should().Contain("ALTER TABLE \"users\".\"users\" ADD COLUMN IF NOT EXISTS \"tenant_id\" varchar(128) NOT NULL DEFAULT 'acme';");
        sql.Should().Contain("CREATE INDEX IF NOT EXISTS \"ix_users_tenant_id\" ON \"users\".\"users\" (\"tenant_id\");");
    }

    [Fact]
    public void BuildDisableRlsSql_ShouldDropPolicyAndDisableRls()
    {
        string sql = PostgreSqlRlsSqlBuilder.BuildDisableRlsSql("attendance", "tickets");

        sql.Should().Contain("DROP POLICY IF EXISTS \"tickets_tenant_isolation_policy\" ON \"attendance\".\"tickets\";");
        sql.Should().Contain("ALTER TABLE \"attendance\".\"tickets\" NO FORCE ROW LEVEL SECURITY;");
        sql.Should().Contain("ALTER TABLE \"attendance\".\"tickets\" DISABLE ROW LEVEL SECURITY;");
    }

    [Theory]
    [InlineData("events; DROP TABLE users;--", "events")]
    [InlineData("events", "events\" OR 1=1--")]
    [InlineData("Events", "events")]
    [InlineData("123schema", "events")]
    [InlineData("", "events")]
    public void BuildEnableRlsSql_ShouldRejectUnsafeIdentifiers(string schema, string table)
    {
        Action act = () => PostgreSqlRlsSqlBuilder.BuildEnableRlsSql(schema, table);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("app_current_tenant")]
    [InlineData("app.current_tenant'; DROP TABLE users;--")]
    [InlineData("APP.tenant")]
    public void BuildEnableRlsSql_ShouldRejectUnsafeSettingNames(string settingName)
    {
        Action act = () => PostgreSqlRlsSqlBuilder.BuildEnableRlsSql("events", "events", settingName: settingName);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("default'; DROP TABLE events;--")]
    [InlineData("tenant with spaces")]
    public void BuildAddTenantColumnSql_ShouldRejectUnsafeDefaultTenantLiteral(string defaultTenantId)
    {
        Action act = () => PostgreSqlRlsSqlBuilder.BuildAddTenantColumnSql("events", "events", defaultTenantId: defaultTenantId);

        act.Should().Throw<ArgumentException>();
    }
}
