using GhaylAI.Framework.Shared.Constants;

namespace GhaylAI.Modules.Automation;

public static class AutomationPermissions
{
    public const string Read = "Permissions.Automation.Read";
    public const string Manage = "Permissions.Automation.Manage";
    public const string Execute = "Permissions.Automation.Execute";
    public const string Connectors = "Permissions.Automation.Connectors";
    public static IReadOnlyList<GhaylPermission> All { get; } =
    [
        new("Read owned knowledge workflows", "Read", "Automation", IsBasic: true),
        new("Manage owned knowledge workflows", "Manage", "Automation", IsBasic: true),
        new("Run owned knowledge workflows", "Execute", "Automation", IsBasic: true),
        new("Manage approved local document connectors", "Connectors", "Automation"),
    ];
}
