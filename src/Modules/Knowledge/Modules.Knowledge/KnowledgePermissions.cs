using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Knowledge.Contracts;

namespace GhaylAI.Modules.Knowledge;

public static class KnowledgePermissions
{
    public const string Read = KnowledgePermissionIds.Read;
    public const string Manage = KnowledgePermissionIds.Manage;
    public const string ManageIndex = "Permissions.Knowledge.ManageIndex";
    public const string ReviewSource = "Permissions.Knowledge.ReviewSource";
    public const string Ask = KnowledgePermissionIds.Ask;
    public static IReadOnlyList<GhaylPermission> All { get; } =
    [
        new("Read authorized knowledge", "Read", "Knowledge", IsBasic: true),
        new("Manage owned knowledge collections", "Manage", "Knowledge", IsBasic: true),
        new("Manage the tenant Knowledge index", "ManageIndex", "Knowledge"),
        new("Review a version of an authorized Knowledge source", "ReviewSource", "Knowledge"),
        new("Ask the knowledge assistant", "Ask", "Knowledge", IsBasic: true),
    ];
}

