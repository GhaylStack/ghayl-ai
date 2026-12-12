namespace GhaylAI.Framework.Shared.Multitenancy;

public static class TenantEnumeration
{
    /// <summary>
    /// Finish enumeration before disposing the store scope. The EF store already returns
    /// a materialized list, so jobs can iterate it without copying every tenant reference.
    /// </summary>
    public static IReadOnlyList<AppTenantInfo> MaterializeTenants(this IEnumerable<AppTenantInfo> tenants)
    {
        ArgumentNullException.ThrowIfNull(tenants);
        return tenants is List<AppTenantInfo> or AppTenantInfo[]
            ? (IReadOnlyList<AppTenantInfo>)tenants
            : tenants.ToArray();
    }
}
