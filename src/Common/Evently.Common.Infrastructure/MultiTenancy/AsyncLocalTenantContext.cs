using Evently.Common.Application.MultiTenancy;

namespace Evently.Common.Infrastructure.MultiTenancy;

public sealed class AsyncLocalTenantContext : ITenantContext, ITenantContextSetter
{
    private readonly AsyncLocal<string?> _currentTenant = new();

    public string? TenantId => _currentTenant.Value;

    public bool HasTenant => !string.IsNullOrWhiteSpace(_currentTenant.Value);

    public IDisposable SetTenant(string? tenantId)
    {
        string? previousTenantId = _currentTenant.Value;
        _currentTenant.Value = string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim();

        return new TenantScope(_currentTenant, previousTenantId);
    }

    private sealed class TenantScope(AsyncLocal<string?> currentTenant, string? previousTenantId) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            currentTenant.Value = previousTenantId;
        }
    }
}
