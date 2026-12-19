namespace Evently.Common.Application.MultiTenancy;

public sealed class TenantOptions
{
    public const string SectionName = "MultiTenancy";

    public bool Enabled { get; set; }

    public bool RequireTenant { get; set; }

    public string? DefaultTenantId { get; set; }

    public string HeaderName { get; set; } = "X-Tenant-Id";

    public string ClaimType { get; set; } = "tenant_id";

    public bool EnableSubdomainResolution { get; set; }

    public string[] ExcludedPaths { get; set; } = ["/health", "/swagger", "/scalar", "/openapi"];
}
