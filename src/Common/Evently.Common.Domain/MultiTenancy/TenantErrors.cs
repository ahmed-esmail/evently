namespace Evently.Common.Domain.MultiTenancy;

public static class TenantErrors
{
    public static readonly Error Missing = Error.Problem(
        "Tenant.Missing",
        "A tenant identifier is required to process this request.");

    public static readonly Error InvalidFormat = Error.Problem(
        "Tenant.InvalidFormat",
        "The supplied tenant identifier contains invalid characters or exceeds the allowed length.");

    public static Error Mismatch(string entityName, string expectedTenantId, string actualTenantId) =>
        Error.Conflict(
            "Tenant.Mismatch",
            $"Entity '{entityName}' belongs to tenant '{actualTenantId}' and cannot be modified under tenant '{expectedTenantId}'.");

    public static Error ReassignmentForbidden(string entityName) =>
        Error.Conflict(
            "Tenant.ReassignmentForbidden",
            $"Changing the tenant ownership of entity '{entityName}' is not permitted.");
}
