using Evently.Common.Infrastructure.Caching;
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
}
