using System.Globalization;
using System.Text.Json;
using Evently.Common.Application.MultiTenancy;
using Evently.Modules.Ticketing.Application.Carts;
using StackExchange.Redis;

namespace Evently.Modules.Ticketing.Infrastructure.Carts;

internal sealed class RedisCartStore(
    IConnectionMultiplexer connectionMultiplexer,
    ITenantContext? tenantContext = null) : ICartStore
{
    private const int ExpirationSeconds = 20 * 60;

    // Atomically updates a cart line inside a Redis hash:
    // KEYS[1] = cart hash key
    // ARGV[1] = ticketTypeId field name
    // ARGV[2] = delta quantity (number)
    // ARGV[3] = unit price (number)
    // ARGV[4] = currency (string)
    // ARGV[5] = max available quantity (-1 for unbounded)
    // ARGV[6] = TTL in seconds
    // Returns 1 if applied, 0 if max available quantity would be exceeded.
    private const string AtomicAddItemScript = """
        local current = redis.call('HGET', KEYS[1], ARGV[1])
        local existingQty = 0
        if current then
            local ok, decoded = pcall(cjson.decode, current)
            if ok and decoded and decoded.Quantity then
                existingQty = tonumber(decoded.Quantity) or 0
            end
        end

        local delta = tonumber(ARGV[2])
        local maxQty = tonumber(ARGV[5])
        local newQty = existingQty + delta

        if maxQty >= 0 and newQty > maxQty then
            return 0
        end

        local payload = cjson.encode({
            TicketTypeId = ARGV[1],
            Quantity = newQty,
            Price = tonumber(ARGV[3]),
            Currency = ARGV[4]
        })

        redis.call('HSET', KEYS[1], ARGV[1], payload)
        redis.call('EXPIRE', KEYS[1], tonumber(ARGV[6]))
        return 1
        """;

    private const string AtomicRemoveItemScript = """
        redis.call('HDEL', KEYS[1], ARGV[1])
        if redis.call('HLEN', KEYS[1]) > 0 then
            redis.call('EXPIRE', KEYS[1], tonumber(ARGV[2]))
        end
        return 1
        """;

    public async Task<Cart> GetAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        IDatabase database = connectionMultiplexer.GetDatabase();
        HashEntry[] entries = await database.HashGetAllAsync(CreateKey(customerId));

        var cart = new Cart { CustomerId = customerId };
        foreach (HashEntry entry in entries)
        {
            if (entry.Value.IsNullOrEmpty)
            {
                continue;
            }

            CartItem? item = JsonSerializer.Deserialize<CartItem>(entry.Value.ToString());
            if (item is not null)
            {
                cart.Items.Add(item);
            }
        }

        return cart;
    }

    public async Task ClearAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        IDatabase database = connectionMultiplexer.GetDatabase();
        await database.KeyDeleteAsync(CreateKey(customerId));
    }

    public async Task AddItemAsync(Guid customerId, CartItem cartItem, CancellationToken cancellationToken = default)
    {
        IDatabase database = connectionMultiplexer.GetDatabase();
        await database.ScriptEvaluateAsync(
            AtomicAddItemScript,
            [CreateKey(customerId)],
            [
                cartItem.TicketTypeId.ToString("D"),
                cartItem.Quantity.ToString(CultureInfo.InvariantCulture),
                cartItem.Price.ToString(CultureInfo.InvariantCulture),
                cartItem.Currency,
                "-1",
                ExpirationSeconds
            ]);
    }

    public async Task<bool> TryAddItemAsync(
        Guid customerId,
        CartItem cartItem,
        decimal maxAvailableQuantity,
        CancellationToken cancellationToken = default)
    {
        IDatabase database = connectionMultiplexer.GetDatabase();
        RedisResult result = await database.ScriptEvaluateAsync(
            AtomicAddItemScript,
            [CreateKey(customerId)],
            [
                cartItem.TicketTypeId.ToString("D"),
                cartItem.Quantity.ToString(CultureInfo.InvariantCulture),
                cartItem.Price.ToString(CultureInfo.InvariantCulture),
                cartItem.Currency,
                maxAvailableQuantity.ToString(CultureInfo.InvariantCulture),
                ExpirationSeconds
            ]);

        return (int)result == 1;
    }

    public async Task RemoveItemAsync(Guid customerId, Guid ticketTypeId, CancellationToken cancellationToken = default)
    {
        IDatabase database = connectionMultiplexer.GetDatabase();
        await database.ScriptEvaluateAsync(
            AtomicRemoveItemScript,
            [CreateKey(customerId)],
            [
                ticketTypeId.ToString("D"),
                ExpirationSeconds
            ]);
    }

    private RedisKey CreateKey(Guid customerId)
    {
        string baseKey = $"carts:v2:{customerId:D}";
        return tenantContext?.HasTenant == true
            ? $"tenant:{tenantContext.TenantId}:{baseKey}"
            : baseKey;
    }
}
