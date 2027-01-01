using System.Text;
using Evently.Common.Infrastructure.Caching;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Evently.Common.UnitTests.Infrastructure;

public sealed class CacheServiceTests
{
    private sealed record CachedItem(Guid Id, string Name);

    [Fact]
    public async Task SetAndGetAsync_ShouldRoundTripSerializedObject()
    {
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var cacheService = new CacheService(distributedCache);
        var expected = new CachedItem(Guid.NewGuid(), "Evently");

        await cacheService.SetAsync("test:item", expected, TimeSpan.FromMinutes(5));
        CachedItem? actual = await cacheService.GetAsync<CachedItem>("test:item");

        actual.Should().Be(expected);
    }

    [Fact]
    public async Task RemoveAsync_ShouldEvictCachedEntry()
    {
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var cacheService = new CacheService(distributedCache);

        await cacheService.SetAsync("test:evict", "value");
        await cacheService.RemoveAsync("test:evict");
        string? actual = await cacheService.GetAsync<string>("test:evict");

        actual.Should().BeNull();
    }

    [Fact]
    public async Task CacheService_ShouldIsolateEntriesPerTenant()
    {
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var tenantContext = new AsyncLocalTenantContext();
        var cacheService = new CacheService(distributedCache, tenantContext);

        using (tenantContext.SetTenant("tenant-a"))
        {
            await cacheService.SetAsync("shared-key", "alpha-value");
        }

        using (tenantContext.SetTenant("tenant-b"))
        {
            string? fromB = await cacheService.GetAsync<string>("shared-key");
            fromB.Should().BeNull();

            await cacheService.SetAsync("shared-key", "beta-value");
        }

        using (tenantContext.SetTenant("tenant-a"))
        {
            string? fromA = await cacheService.GetAsync<string>("shared-key");
            fromA.Should().Be("alpha-value");
        }
    }

    [Fact]
    public async Task GetAsync_ShouldRecoverGracefully_WhenCachedJsonIsCorrupt()
    {
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        await distributedCache.SetAsync("corrupt:item", Encoding.UTF8.GetBytes("{not-valid-json"));
        var cacheService = new CacheService(distributedCache);

        CachedItem? result = await cacheService.GetAsync<CachedItem>("corrupt:item");

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetOrCreateAsync_ShouldCoalesceConcurrentMisses_AndInvokeFactoryOnce()
    {
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var cacheService = new CacheService(distributedCache);
        int factoryCalls = 0;

        Task<CachedItem>[] tasks = Enumerable.Range(0, 30)
            .Select(_ => cacheService.GetOrCreateAsync(
                "stampede:key",
                async ct =>
                {
                    Interlocked.Increment(ref factoryCalls);
                    await Task.Delay(50, ct);
                    return new CachedItem(Guid.Empty, "coalesced");
                },
                TimeSpan.FromMinutes(1)))
            .ToArray();

        CachedItem[] results = await Task.WhenAll(tasks);

        factoryCalls.Should().Be(1);
        results.Should().AllSatisfy(item => item.Name.Should().Be("coalesced"));
    }
}
