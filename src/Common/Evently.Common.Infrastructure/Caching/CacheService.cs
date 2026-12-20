using System.Buffers;
using System.Text.Json;
using Evently.Common.Application.Caching;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Infrastructure.Diagnostics;
using Microsoft.Extensions.Caching.Distributed;

namespace Evently.Common.Infrastructure.Caching;

internal sealed class CacheService(
    IDistributedCache cache,
    ITenantContext? tenantContext = null) : ICacheService
{
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        string scopedKey = ScopeKey(key);
        byte[]? bytes = await cache.GetAsync(scopedKey, cancellationToken);

        if (bytes is null)
        {
            EventlyMetrics.RecordCacheLookup("miss");
            return default;
        }

        try
        {
            T? value = Deserialize<T>(bytes);
            EventlyMetrics.RecordCacheLookup("hit");
            return value;
        }
        catch (JsonException)
        {
            EventlyMetrics.RecordCacheLookup("corrupt");
            await cache.RemoveAsync(scopedKey, cancellationToken);
            return default;
        }
    }

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        byte[] bytes = Serialize(value);

        return cache.SetAsync(ScopeKey(key), bytes, CacheOptions.Create(expiration), cancellationToken);
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        cache.RemoveAsync(ScopeKey(key), cancellationToken);

    private string ScopeKey(string key) =>
        tenantContext?.HasTenant == true
            ? $"tenant:{tenantContext.TenantId}:{key}"
            : key;

    private static T? Deserialize<T>(byte[] bytes)
    {
        return JsonSerializer.Deserialize<T>(bytes);
    }

    private static byte[] Serialize<T>(T value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        JsonSerializer.Serialize(writer, value);
        return buffer.WrittenSpan.ToArray();
    }
}
