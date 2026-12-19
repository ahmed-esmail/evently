using System.Data.Common;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class TenantAwareDbConnectionFactoryTests
{
    [Fact]
    public async Task OpenConnectionAsync_ShouldNotExecuteSetConfig_WhenDisabled()
    {
        await using var fakeConnection = new FakeDbConnection();
        var innerFactory = new FakeDbConnectionFactory(fakeConnection);

        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var factory = new TenantAwareDbConnectionFactory(
            innerFactory,
            tenantContext,
            Options.Create(new TenantOptions { Enabled = false }));

        await using DbConnection result = await factory.OpenConnectionAsync();

        result.Should().BeSameAs(fakeConnection);
        fakeConnection.ExecutedCommands.Should().BeEmpty();
    }

    [Fact]
    public async Task OpenConnectionAsync_ShouldSetTenantConfig_WhenEnabledAndTenantPresent()
    {
        await using var fakeConnection = new FakeDbConnection();
        var innerFactory = new FakeDbConnectionFactory(fakeConnection);

        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-beta");
        var factory = new TenantAwareDbConnectionFactory(
            innerFactory,
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using DbConnection result = await factory.OpenConnectionAsync();

        result.Should().BeSameAs(fakeConnection);
        fakeConnection.ExecutedCommands.Should().ContainSingle();
        ExecutedDbCommand command = fakeConnection.ExecutedCommands[0];
        command.CommandText.Should().Be(TenantSessionConfigurator.SetTenantCommandText);
        command.Parameters[TenantSessionConfigurator.TenantParameterName].Should().Be("tenant-beta");
    }

    [Fact]
    public async Task OpenConnectionAsync_ShouldResetTenantConfig_WhenEnabledAndNoTenantPresent()
    {
        await using var fakeConnection = new FakeDbConnection();
        var innerFactory = new FakeDbConnectionFactory(fakeConnection);

        var tenantContext = new AsyncLocalTenantContext();
        var factory = new TenantAwareDbConnectionFactory(
            innerFactory,
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using DbConnection _ = await factory.OpenConnectionAsync();

        fakeConnection.ExecutedCommands.Should().ContainSingle();
        fakeConnection.ExecutedCommands[0].Parameters[TenantSessionConfigurator.TenantParameterName]
            .Should().Be(string.Empty);
    }

    [Fact]
    public async Task OpenConnectionAsync_ShouldDisposeConnectionAndRethrow_WhenSetConfigFails()
    {
        await using var fakeConnection = new FakeDbConnection
        {
            ExceptionToThrowOnExecute = new InvalidOperationException("Simulated DB failure")
        };

        var innerFactory = new FakeDbConnectionFactory(fakeConnection);

        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-gamma");
        var factory = new TenantAwareDbConnectionFactory(
            innerFactory,
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        Func<Task> act = async () =>
        {
            await using DbConnection _ = await factory.OpenConnectionAsync();
        };

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Simulated DB failure");
        fakeConnection.IsDisposed.Should().BeTrue();
    }
}
