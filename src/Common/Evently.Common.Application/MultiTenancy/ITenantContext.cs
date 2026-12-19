namespace Evently.Common.Application.MultiTenancy;

public interface ITenantContext
{
    string? TenantId { get; }

    bool HasTenant { get; }
}
