using Evently.Common.Application.Authorization;
using Evently.Common.Application.Caching;
using Evently.Common.Domain;
using Evently.Modules.Users.Application.Users.GetUserPermissions;
using MediatR;

namespace Evently.Modules.Users.Infrastructure.Authorization;

internal sealed class PermissionService(ISender sender, ICacheService cacheService) : IPermissionService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<Result<PermissionsResponse>> GetUserPermissionsAsync(string identityId)
    {
        string cacheKey = $"users:permissions:{identityId}";

        PermissionsResponse? cachedPermissions = await cacheService.GetAsync<PermissionsResponse>(cacheKey);

        if (cachedPermissions is not null)
        {
            return cachedPermissions;
        }

        Result<PermissionsResponse> result = await sender.Send(new GetUserPermissionsQuery(identityId));

        if (result.IsSuccess)
        {
            await cacheService.SetAsync(cacheKey, result.Value, CacheDuration);
        }

        return result;
    }
}
