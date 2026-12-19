using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class TenantConnectionInterceptorTests
{
    [Fact]
    public async Task ConnectionOpenedAsync_ShouldDoNothing_WhenMultiTenancyDisabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantConnectionInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = false }));

        await using var connection = new FakeDbConnection();
        ConnectionEndEventData eventData = CreateConnectionEventData(connection, isAsync: true);

        await interceptor.ConnectionOpenedAsync(connection, eventData);

        connection.ExecutedCommands.Should().BeEmpty();
    }

    [Fact]
    public async Task ConnectionOpenedAsync_ShouldSetTenantConfig_WhenEnabledAndTenantPresent()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantConnectionInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using var connection = new FakeDbConnection();
        ConnectionEndEventData eventData = CreateConnectionEventData(connection, isAsync: true);

        await interceptor.ConnectionOpenedAsync(connection, eventData);

        connection.ExecutedCommands.Should().ContainSingle();
        ExecutedDbCommand executed = connection.ExecutedCommands[0];
        executed.CommandText.Should().Be(TenantSessionConfigurator.SetTenantCommandText);
        executed.Parameters.Should().ContainKey(TenantSessionConfigurator.TenantParameterName)
            .WhoseValue.Should().Be("tenant-alpha");
    }

    [Fact]
    public async Task ConnectionOpenedAsync_ShouldResetTenantConfigToEmpty_WhenNoTenantPresent()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var interceptor = new TenantConnectionInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using var connection = new FakeDbConnection();
        ConnectionEndEventData eventData = CreateConnectionEventData(connection, isAsync: true);

        await interceptor.ConnectionOpenedAsync(connection, eventData);

        connection.ExecutedCommands.Should().ContainSingle();
        connection.ExecutedCommands[0].Parameters[TenantSessionConfigurator.TenantParameterName]
            .Should().Be(string.Empty);
    }

    [Fact]
    public void ConnectionOpened_ShouldSetTenantConfigSynchronously_WhenEnabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-sync");
        var interceptor = new TenantConnectionInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        using var connection = new FakeDbConnection();
        ConnectionEndEventData eventData = CreateConnectionEventData(connection, isAsync: false);

        interceptor.ConnectionOpened(connection, eventData);

        connection.ExecutedCommands.Should().ContainSingle();
        connection.ExecutedCommands[0].Parameters[TenantSessionConfigurator.TenantParameterName]
            .Should().Be("tenant-sync");
    }

    private static ConnectionEndEventData CreateConnectionEventData(
        FakeDbConnection connection,
        bool isAsync)
    {
        ILoggingOptions loggingOptions = Substitute.For<ILoggingOptions>();
        loggingOptions.WarningsConfiguration.Returns(new WarningsConfiguration());

        var eventDefinition = new EventDefinition(
            loggingOptions,
            new EventId(1, "ConnectionOpened"),
            LogLevel.Debug,
            "ConnectionOpened",
            _ => (_, _) =>
            {
                // No-op logger delegate for unit tests.
            });

        return new ConnectionEndEventData(
            eventDefinition,
            (_, _) => string.Empty,
            connection,
            context: null,
            connectionId: Guid.NewGuid(),
            async: isAsync,
            startTime: DateTimeOffset.UtcNow,
            duration: TimeSpan.Zero);
    }
}
