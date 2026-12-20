using System.Security.Claims;
using Evently.Common.Application.Authorization;
using Evently.Common.Application.Exceptions;
using Evently.Common.Application.MultiTenancy;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Evently.Common.Infrastructure.Authorization;

internal sealed class CustomClaimsTransformation(IServiceScopeFactory serviceScopeFactory) : IClaimsTransformation
{
    private const string PermissionsIdentityAuthenticationType = "EventlyPermissions";

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            principal.Identities.Any(i => string.Equals(i.AuthenticationType, PermissionsIdentityAuthenticationType, StringComparison.Ordinal)) ||
            principal.HasClaim(c => c.Type == CustomClaims.Permission))
        {
            return principal;
        }

        using IServiceScope scope = serviceScopeFactory.CreateScope();

        using IDisposable? tenantScope = TryEstablishTenantScope(principal, scope.ServiceProvider);

        IPermissionService permissionService = scope.ServiceProvider.GetRequiredService<IPermissionService>();

        string identityId = principal.GetIdentityId();

        Result<PermissionsResponse> result = await permissionService.GetUserPermissionsAsync(identityId);

        if (result.IsFailure)
        {
            throw new EventlyException(nameof(IPermissionService.GetUserPermissionsAsync), result.Error);
        }

        var claimsIdentity = new ClaimsIdentity(PermissionsIdentityAuthenticationType);

        if (!principal.HasClaim(c => c.Type == CustomClaims.Sub &&
            string.Equals(c.Value, result.Value.UserId.ToString(), StringComparison.Ordinal)))
        {
            claimsIdentity.AddClaim(new Claim(CustomClaims.Sub, result.Value.UserId.ToString()));
        }

        foreach (string permission in result.Value.Permissions)
        {
            claimsIdentity.AddClaim(new Claim(CustomClaims.Permission, permission));
        }

        principal.AddIdentity(claimsIdentity);

        return principal;
    }

    private static IDisposable? TryEstablishTenantScope(ClaimsPrincipal principal, IServiceProvider serviceProvider)
    {
        TenantOptions? tenantOptions = serviceProvider.GetService<IOptions<TenantOptions>>()?.Value;
        ITenantContext? tenantContext = serviceProvider.GetService<ITenantContext>();
        ITenantContextSetter? tenantContextSetter = serviceProvider.GetService<ITenantContextSetter>();

        if (tenantOptions is not { Enabled: true } ||
            tenantContext is null ||
            tenantContextSetter is null ||
            tenantContext.HasTenant)
        {
            return null;
        }

        string? tenantId = null;

        if (!string.IsNullOrWhiteSpace(tenantOptions.ClaimType))
        {
            tenantId = principal.FindFirst(tenantOptions.ClaimType)?.Value;
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            HttpContext? httpContext = serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext;
            if (httpContext is not null &&
                !string.IsNullOrWhiteSpace(tenantOptions.HeaderName) &&
                httpContext.Request.Headers.TryGetValue(tenantOptions.HeaderName, out StringValues headerValue) &&
                !StringValues.IsNullOrEmpty(headerValue))
            {
                tenantId = headerValue.ToString();
            }
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            tenantId = tenantOptions.DefaultTenantId;
        }

        return string.IsNullOrWhiteSpace(tenantId) ? null : tenantContextSetter.SetTenant(tenantId.Trim());
    }
}
