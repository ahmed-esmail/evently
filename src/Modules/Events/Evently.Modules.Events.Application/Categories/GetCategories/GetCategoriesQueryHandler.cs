using System.Data.Common;
using Dapper;
using Evently.Common.Application.Caching;
using Evently.Common.Application.Data;
using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Modules.Events.Application.Abstractions.Caching;
using Evently.Modules.Events.Application.Categories.GetCategory;

namespace Evently.Modules.Events.Application.Categories.GetCategories;

internal sealed class GetCategoriesQueryHandler(
    IDbConnectionFactory dbConnectionFactory,
    ICacheService cacheService)
    : IQueryHandler<GetCategoriesQuery, IReadOnlyCollection<CategoryResponse>>
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<Result<IReadOnlyCollection<CategoryResponse>>> Handle(
        GetCategoriesQuery request,
        CancellationToken cancellationToken)
    {
        List<CategoryResponse> categories = await cacheService.GetOrCreateAsync(
            EventsCacheKeys.Categories,
            async ct =>
            {
                await using DbConnection connection = await dbConnectionFactory.OpenConnectionAsync();

                const string sql =
                    $"""
                     SELECT
                         id AS {nameof(CategoryResponse.Id)},
                         name AS {nameof(CategoryResponse.Name)},
                         is_archived AS {nameof(CategoryResponse.IsArchived)}
                     FROM events.categories
                     ORDER BY name ASC, id ASC
                     """;

                return (await connection.QueryAsync<CategoryResponse>(
                    new CommandDefinition(sql, request, cancellationToken: ct))).AsList();
            },
            CacheDuration,
            cancellationToken);

        return categories;
    }
}
