using GhaylAI.Framework.Shared.Constants;

namespace GhaylAI.Modules.Workflows.Contracts;

public static class WorkflowPermissions
{
    public const string ManageDefinitions = "Permissions.Workflows.ManageDefinitions";
    public const string Request = "Permissions.Workflows.Request";
    public const string Approve = "Permissions.Workflows.Approve";
    public const string Delegate = "Permissions.Workflows.Delegate";

    public static IReadOnlyList<GhaylPermission> All { get; } =
    [
        new("Manage approval paths", "ManageDefinitions", "Workflows"),
        new("Submit workflow requests", "Request", "Workflows", IsBasic: true),
        new("Decide approval steps", "Approve", "Workflows"),
        new("Delegate approval authority", "Delegate", "Workflows"),
    ];
}
