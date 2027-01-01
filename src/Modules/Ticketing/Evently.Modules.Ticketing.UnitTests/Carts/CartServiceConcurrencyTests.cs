using System.Collections.Concurrent;
using System.Text.Json;
using Evently.Common.Application.Caching;
using Evently.Modules.Ticketing.Application.Carts;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Carts;

public sealed class CartServiceConcurrencyTests
{
    [Fact]
    public async Task AddItemAsync_ShouldNotLoseUpdates_UnderConcurrentAdditions()
    {
        var cacheService = new InMemoryCacheService();
        var cartService = new CartService(cacheService);

        var customerId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        const int parallelCalls = 25;

        Task[] tasks = Enumerable.Range(0, parallelCalls)
            .Select(_ => cartService.AddItemAsync(
                customerId,
                new CartItem
                {
                    TicketTypeId = ticketTypeId,
                    Quantity = 1m,
                    Price = 50m,
                    Currency = "USD"
                }))
            .ToArray();

        await Task.WhenAll(tasks);

        Cart cart = await cartService.GetAsync(customerId);
        cart.Items.Should().ContainSingle();
        cart.Items[0].Quantity.Should().Be(parallelCalls);
    }

    [Fact]
    public async Task TryAddItemAsync_ShouldRespectMaxAvailableQuantity_UnderConcurrency()
    {
        var cacheService = new InMemoryCacheService();
        var cartService = new CartService(cacheService);

        var customerId = Guid.NewGuid();
        var ticketTypeId = Guid.NewGuid();
        const int availableQuantity = 5;

        Task<bool>[] tasks = Enumerable.Range(0, 20)
            .Select(_ => cartService.TryAddItemAsync(
                customerId,
                new CartItem
                {
                    TicketTypeId = ticketTypeId,
                    Quantity = 1m,
                    Price = 50m,
                    Currency = "USD"
                },
                availableQuantity))
            .ToArray();

        bool[] outcomes = await Task.WhenAll(tasks);

        outcomes.Count(x => x).Should().Be(availableQuantity);
        Cart cart = await cartService.GetAsync(customerId);
        cart.Items.Should().ContainSingle();
        cart.Items[0].Quantity.Should().Be(availableQuantity);
    }

    private sealed class InMemoryCacheService : ICacheService
    {
        private readonly ConcurrentDictionary<string, string> _store = new(StringComparer.Ordinal);

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            if (_store.TryGetValue(key, out string? json))
            {
                return Task.FromResult(JsonSerializer.Deserialize<T>(json));
            }

            return Task.FromResult<T?>(default);
        }

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiration = null,
            CancellationToken cancellationToken = default)
        {
            _store[key] = JsonSerializer.Serialize(value);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _store.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public async Task<T> GetOrCreateAsync<T>(
            string key,
            Func<CancellationToken, Task<T>> factory,
            TimeSpan? expiration = null,
            CancellationToken cancellationToken = default)
        {
            T? existing = await GetAsync<T>(key, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }

            T created = await factory(cancellationToken);
            await SetAsync(key, created, expiration, cancellationToken);
            return created;
        }
    }
}
