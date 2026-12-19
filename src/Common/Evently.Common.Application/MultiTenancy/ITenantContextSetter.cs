namespace Evently.Common.Application.MultiTenancy;

public interface ITenantContextSetter
{
    IDisposable SetTenant(string? tenantId);
}
