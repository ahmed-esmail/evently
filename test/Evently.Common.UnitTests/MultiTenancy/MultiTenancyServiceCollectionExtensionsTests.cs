using System.Data.Common;
using Evently.Common.Application.Data;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class MultiTenancyServiceCollectionExtensionsTests
{
    [Fact]
    public void AddMultiTenancy_ShouldBindOptionsAndRegisterSharedTenantContext()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MultiTenancy:Enabled"] = "true",
                ["MultiTenancy:RequireTenant"] = "true",
                ["MultiTenancy:DefaultTenantId"] = "default-org",
                ["MultiTenancy:HeaderName"] = "X-Org-Id",
                ["MultiTenancy:ClaimType"] = "org_id",
                ["MultiTenancy:EnableSubdomainResolution"] = "true",
                ["MultiTenancy:ExcludedPaths:0"] = "/health",
                ["MultiTenancy:ExcludedPaths:1"] = "/metrics"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddMultiTenancy(configuration);

        using ServiceProvider provider = services.BuildServiceProvider();

        TenantOptions options = provider.GetRequiredService<IOptions<TenantOptions>>().Value;
        options.Enabled.Should().BeTrue();
        options.RequireTenant.Should().BeTrue();
        options.DefaultTenantId.Should().Be("default-org");
        options.HeaderName.Should().Be("X-Org-Id");
        options.ClaimType.Should().Be("org_id");
        options.EnableSubdomainResolution.Should().BeTrue();
        options.ExcludedPaths.Should().Equal("/health", "/metrics");

        ITenantContext context = provider.GetRequiredService<ITenantContext>();
        ITenantContextSetter setter = provider.GetRequiredService<ITenantContextSetter>();
        ReferenceEquals(context, setter).Should().BeTrue();

        using (setter.SetTenant("acme"))
        {
            context.TenantId.Should().Be("acme");
            context.HasTenant.Should().BeTrue();
        }

        provider.GetRequiredService<TenantConnectionInterceptor>().Should().NotBeNull();
        provider.GetRequiredService<TenantSaveChangesInterceptor>().Should().NotBeNull();
    }

    [Fact]
    public async Task AddMultiTenancy_ShouldDecorateRegisteredDbConnectionFactoryIdempotently()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MultiTenancy:Enabled"] = "true"
            })
            .Build();

        await using var fakeConnection = new FakeDbConnection();
        IDbConnectionFactory innerFactory = new FakeDbConnectionFactory(fakeConnection);

        var services = new ServiceCollection();
        services.AddScoped(_ => innerFactory);

        services.AddMultiTenancy(configuration);
        services.AddMultiTenancy(configuration);

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        ITenantContextSetter setter = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        IDbConnectionFactory resolvedFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();

        resolvedFactory.Should().BeOfType<TenantAwareDbConnectionFactory>();

        using (setter.SetTenant("tenant-di"))
        {
            await using DbConnection _ = await resolvedFactory.OpenConnectionAsync();
        }

        fakeConnection.ExecutedCommands.Should().ContainSingle();
        fakeConnection.ExecutedCommands[0].Parameters[TenantSessionConfigurator.TenantParameterName]
            .Should().Be("tenant-di");
    }

    [Fact]
    public void AddTenantInterceptors_ShouldAttachRegisteredInterceptorsAndIgnoreWhenNotRegistered()
    {
        var emptyServices = new ServiceCollection();
        using ServiceProvider emptyProvider = emptyServices.BuildServiceProvider();
        var emptyBuilder = new DbContextOptionsBuilder();
        emptyBuilder.AddTenantInterceptors(emptyProvider);

        CoreOptionsExtension? emptyCore = emptyBuilder.Options.FindExtension<CoreOptionsExtension>();
        emptyCore?.Interceptors.Should().BeNullOrEmpty();

        IConfiguration configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddMultiTenancy(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        var builder = new DbContextOptionsBuilder();
        builder.AddTenantInterceptors(provider);

        CoreOptionsExtension? core = builder.Options.FindExtension<CoreOptionsExtension>();
        core.Should().NotBeNull();
        core!.Interceptors.Should().Contain(interceptor => interceptor is TenantConnectionInterceptor);
        core.Interceptors.Should().Contain(interceptor => interceptor is TenantSaveChangesInterceptor);
    }
}
