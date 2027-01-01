using System.Collections.Concurrent;
using Evently.Common.Application.Caching;

namespace Evently.Modules.Ticketing.Application.Carts;

public sealed class CartService(ICacheService cacheService, ICartStore? cartStore = null)
{
    private static readonly TimeSpan DefaultExpiration = TimeSpan.FromMinutes(20);
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> CustomerLocks = new();

    public Task<Cart> GetAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        if (cartStore is not null)
        {
            return cartStore.GetAsync(customerId, cancellationToken);
        }

        return GetFromCacheAsync(customerId, cancellationToken);
    }

    public async Task ClearAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        if (cartStore is not null)
        {
            await cartStore.ClearAsync(customerId, cancellationToken);
            return;
        }

        SemaphoreSlim gate = CustomerLocks.GetOrAdd(customerId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            string cacheKey = CreateCacheKey(customerId);
            var cart = Cart.CreateDefault(customerId);
            await cacheService.SetAsync(cacheKey, cart, DefaultExpiration, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task AddItemAsync(Guid customerId, CartItem cartItem, CancellationToken cancellationToken = default)
    {
        if (cartStore is not null)
        {
            await cartStore.AddItemAsync(customerId, cartItem, cancellationToken);
            return;
        }

        SemaphoreSlim gate = CustomerLocks.GetOrAdd(customerId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            string cacheKey = CreateCacheKey(customerId);
            Cart cart = await GetFromCacheAsync(customerId, cancellationToken);

            CartItem? existingCartItem = cart.Items.Find(c => c.TicketTypeId == cartItem.TicketTypeId);

            if (existingCartItem is null)
            {
                cart.Items.Add(cartItem);
            }
            else
            {
                existingCartItem.Quantity += cartItem.Quantity;
                existingCartItem.Price = cartItem.Price;
                existingCartItem.Currency = cartItem.Currency;
            }

            await cacheService.SetAsync(cacheKey, cart, DefaultExpiration, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<bool> TryAddItemAsync(
        Guid customerId,
        CartItem cartItem,
        decimal maxAvailableQuantity,
        CancellationToken cancellationToken = default)
    {
        if (cartStore is not null)
        {
            return await cartStore.TryAddItemAsync(customerId, cartItem, maxAvailableQuantity, cancellationToken);
        }

        SemaphoreSlim gate = CustomerLocks.GetOrAdd(customerId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            string cacheKey = CreateCacheKey(customerId);
            Cart cart = await GetFromCacheAsync(customerId, cancellationToken);

            CartItem? existingCartItem = cart.Items.Find(c => c.TicketTypeId == cartItem.TicketTypeId);
            decimal currentQuantity = existingCartItem?.Quantity ?? 0m;

            if (maxAvailableQuantity < currentQuantity + cartItem.Quantity)
            {
                return false;
            }

            if (existingCartItem is null)
            {
                cart.Items.Add(cartItem);
            }
            else
            {
                existingCartItem.Quantity += cartItem.Quantity;
                existingCartItem.Price = cartItem.Price;
                existingCartItem.Currency = cartItem.Currency;
            }

            await cacheService.SetAsync(cacheKey, cart, DefaultExpiration, cancellationToken);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task RemoveItemAsync(Guid customerId, Guid ticketTypeId, CancellationToken cancellationToken = default)
    {
        if (cartStore is not null)
        {
            await cartStore.RemoveItemAsync(customerId, ticketTypeId, cancellationToken);
            return;
        }

        SemaphoreSlim gate = CustomerLocks.GetOrAdd(customerId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            string cacheKey = CreateCacheKey(customerId);
            Cart cart = await GetFromCacheAsync(customerId, cancellationToken);

            CartItem? cartItem = cart.Items.Find(c => c.TicketTypeId == ticketTypeId);

            if (cartItem is null)
            {
                return;
            }

            cart.Items.Remove(cartItem);

            await cacheService.SetAsync(cacheKey, cart, DefaultExpiration, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Cart> GetFromCacheAsync(Guid customerId, CancellationToken cancellationToken)
    {
        string cacheKey = CreateCacheKey(customerId);

        Cart cart = await cacheService.GetAsync<Cart>(cacheKey, cancellationToken) ??
                    Cart.CreateDefault(customerId);

        return cart;
    }

    private static string CreateCacheKey(Guid customerId) => $"carts:{customerId}";
}
