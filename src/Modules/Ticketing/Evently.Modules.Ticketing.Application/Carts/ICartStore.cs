namespace Evently.Modules.Ticketing.Application.Carts;

public interface ICartStore
{
    Task<Cart> GetAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task ClearAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task AddItemAsync(Guid customerId, CartItem cartItem, CancellationToken cancellationToken = default);

    Task<bool> TryAddItemAsync(
        Guid customerId,
        CartItem cartItem,
        decimal maxAvailableQuantity,
        CancellationToken cancellationToken = default);

    Task RemoveItemAsync(Guid customerId, Guid ticketTypeId, CancellationToken cancellationToken = default);
}
