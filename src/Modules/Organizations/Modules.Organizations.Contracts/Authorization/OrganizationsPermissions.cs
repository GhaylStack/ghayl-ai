using GhaylAI.Framework.Shared.Constants;

namespace GhaylAI.Modules.Organizations.Contracts.Authorization;

public static class OrganizationsPermissions
{
    public const string Resource = "Organizations";
    public const string View = "Permissions.Organizations.View";
    public const string ManageHierarchy = "Permissions.Organizations.ManageHierarchy";
    public const string ManageMembers = "Permissions.Organizations.ManageMembers";
    public const string ManageGrants = "Permissions.Organizations.ManageGrants";
    public const string AccessAll = "Permissions.Organizations.AccessAll";

    public static IReadOnlyList<GhaylPermission> All { get; } =
    [
        new("View organization units", "View", Resource, IsBasic: true),
        new("Manage organization hierarchy", "ManageHierarchy", Resource),
        new("Manage organization memberships", "ManageMembers", Resource),
        new("Administer organization scope grants", "ManageGrants", Resource),
        new("Access all units in the current tenant", "AccessAll", Resource),
    ];

    public static bool CanScope(string permission, IEnumerable<IOrganizationScopePermissions> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        if (permission is AccessAll or ManageGrants || !PermissionConstants.Admin.Any(p => p.Name == permission))
            return false;
        return permission is View or ManageHierarchy or ManageMembers ||
            providers.Any(provider => provider.Permissions.Contains(permission, StringComparer.Ordinal));
    }
}
