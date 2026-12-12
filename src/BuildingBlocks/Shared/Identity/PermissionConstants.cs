namespace GhaylAI.Framework.Shared.Constants;

/// <summary>
/// Central permission registry. Each module/component contributes its own permissions
/// via <see cref="Register"/> during startup. The registry has no built-ins — every
/// permission is owned by the module it belongs to.
/// </summary>
public static class PermissionConstants
{
    private static readonly Lock Gate = new();
    private static volatile Snapshot _current = new([]);

    // Publish the four views together. Readers never enumerate a list undergoing registration.
    private sealed class Snapshot(GhaylPermission[] permissions)
    {
        public IReadOnlyList<GhaylPermission> AllView { get; } = Array.AsReadOnly(permissions);
        public IReadOnlyList<GhaylPermission> RootView { get; } = Array.AsReadOnly(Array.FindAll(permissions, p => p.IsRoot));
        public IReadOnlyList<GhaylPermission> AdminView { get; } = Array.AsReadOnly(Array.FindAll(permissions, p => !p.IsRoot));
        public IReadOnlyList<GhaylPermission> BasicView { get; } = Array.AsReadOnly(Array.FindAll(permissions, p => p.IsBasic));
    }

    public const string RequiredPermissionPolicyName = "RequiredPermission";

    /// <summary>
    /// Registers permissions from a module/component. Duplicates (by Name) are skipped.
    /// </summary>
    public static void Register(IEnumerable<GhaylPermission> additionalPermissions)
    {
        ArgumentNullException.ThrowIfNull(additionalPermissions);
        GhaylPermission[] incoming = additionalPermissions.ToArray();
        lock (Gate)
        {
            var existing = _current.AllView;
            var names = existing.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var additions = incoming.Where(p => names.Add(p.Name)).ToArray();
            if (additions.Length != 0)
            {
                _current = new Snapshot([.. existing, .. additions]);
            }
        }
    }

    public static IReadOnlyList<GhaylPermission> All => _current.AllView;
    public static IReadOnlyList<GhaylPermission> Root => _current.RootView;
    public static IReadOnlyList<GhaylPermission> Admin => _current.AdminView;
    public static IReadOnlyList<GhaylPermission> Basic => _current.BasicView;
}

public record GhaylPermission(string Description, string Action, string Resource, bool IsBasic = false, bool IsRoot = false)
{
    public string Name => NameFor(Action, Resource);
    public static string NameFor(string action, string resource)
    {
        return $"Permissions.{resource}.{action}";
    }
}
