using System.Buffers;
using System.Collections.Concurrent;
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
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _stampedeLocks = new(StringComparer.Ordinal);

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

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factory);

        (bool hit, T? cached) = await TryGetInternalAsync<T>(key, cancellationToken);
        if (hit)
        {
            return cached!;
        }

        string scopedKey = ScopeKey(key);
        SemaphoreSlim gate = _stampedeLocks.GetOrAdd(scopedKey, static _ => new SemaphoreSlim(1, 1));

        if (gate.CurrentCount == 0)
        {
            EventlyMetrics.RecordCacheStampedeWait();
        }

        await gate.WaitAsync(cancellationToken);

        try
        {
            (bool recheckedHit, T? recheckedValue) = await TryGetInternalAsync<T>(key, cancellationToken);
            if (recheckedHit)
            {
                return recheckedValue!;
            }

            T created = await factory(cancellationToken);
            if (created is not null)
            {
                await SetAsync(key, created, expiration, cancellationToken);
            }

            return created;
        }
        finally
        {
            gate.Release();
            if (gate.CurrentCount == 1)
            {
                _stampedeLocks.TryRemove(new KeyValuePair<string, SemaphoreSlim>(scopedKey, gate));
            }
        }
    }

    private async Task<(bool Hit, T? Value)> TryGetInternalAsync<T>(string key, CancellationToken cancellationToken)
    {
        string scopedKey = ScopeKey(key);
        byte[]? bytes = await cache.GetAsync(scopedKey, cancellationToken);

        if (bytes is null)
        {
            EventlyMetrics.RecordCacheLookup("miss");
            return (false, default);
        }

        try
        {
            T? value = Deserialize<T>(bytes);
            EventlyMetrics.RecordCacheLookup("hit");
            return (true, value);
        }
        catch (JsonException)
        {
            EventlyMetrics.RecordCacheLookup("corrupt");
            await cache.RemoveAsync(scopedKey, cancellationToken);
            return (false, default);
        }
    }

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
