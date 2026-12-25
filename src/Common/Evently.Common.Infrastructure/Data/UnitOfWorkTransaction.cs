using Evently.Common.Application.Data;
using Microsoft.EntityFrameworkCore.Storage;

namespace Evently.Common.Infrastructure.Data;

// Dispose the EF transaction so the context releases its reference as well as the underlying connection.
public sealed class UnitOfWorkTransaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
{
    public Task CommitAsync(CancellationToken cancellationToken = default) =>
        transaction.CommitAsync(cancellationToken);

    public ValueTask DisposeAsync() => transaction.DisposeAsync();
}
