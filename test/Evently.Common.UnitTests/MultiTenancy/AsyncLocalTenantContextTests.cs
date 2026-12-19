using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class AsyncLocalTenantContextTests
{
    [Fact]
    public void InitialState_ShouldHaveNoTenant()
    {
        var context = new AsyncLocalTenantContext();

        context.TenantId.Should().BeNull();
        context.HasTenant.Should().BeFalse();
    }

    [Fact]
    public void SetTenant_ShouldSetAndRestoreTenantOnDispose()
    {
        var context = new AsyncLocalTenantContext();

        using (context.SetTenant("  tenant-alpha  "))
        {
            context.TenantId.Should().Be("tenant-alpha");
            context.HasTenant.Should().BeTrue();
        }

        context.TenantId.Should().BeNull();
        context.HasTenant.Should().BeFalse();
    }

    [Fact]
    public void SetTenant_ShouldSupportNestedScopesAndIdempotentDispose()
    {
        var context = new AsyncLocalTenantContext();

        using IDisposable outerScope = context.SetTenant("tenant-outer");
        context.TenantId.Should().Be("tenant-outer");

        Action disposeInner;
        using (IDisposable innerScope = context.SetTenant("tenant-inner"))
        {
            context.TenantId.Should().Be("tenant-inner");
            disposeInner = innerScope.Dispose;
        }

        context.TenantId.Should().Be("tenant-outer");

        // Disposing inner scope a second time must not clobber a subsequent scope.
        using IDisposable secondInnerScope = context.SetTenant("tenant-second");
        disposeInner();
        context.TenantId.Should().Be("tenant-second");
    }

    [Fact]
    public void SetTenant_WithWhitespace_ShouldClearTenant()
    {
        var context = new AsyncLocalTenantContext();

        using IDisposable outerScope = context.SetTenant("tenant-alpha");
        using (context.SetTenant("   "))
        {
            context.TenantId.Should().BeNull();
            context.HasTenant.Should().BeFalse();
        }

        context.TenantId.Should().Be("tenant-alpha");
    }

    [Fact]
    public async Task SetTenant_ShouldIsolateConcurrentAsyncFlows()
    {
        var context = new AsyncLocalTenantContext();

        Task<string?> flowA = Task.Run(async () =>
        {
            using IDisposable scope = context.SetTenant("tenant-a");
            await Task.Delay(15);
            return context.TenantId;
        });

        Task<string?> flowB = Task.Run(async () =>
        {
            using IDisposable scope = context.SetTenant("tenant-b");
            await Task.Delay(15);
            return context.TenantId;
        });

        string?[] results = await Task.WhenAll(flowA, flowB);

        results.Should().Equal("tenant-a", "tenant-b");
        context.TenantId.Should().BeNull();
    }
}
