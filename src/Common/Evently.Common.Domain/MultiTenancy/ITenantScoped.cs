namespace Evently.Common.Domain.MultiTenancy;

public interface ITenantScoped
{
    string TenantId { get; }
}
