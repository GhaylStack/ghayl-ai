using GhaylAI.Framework.Shared.Constants;

namespace GhaylAI.Modules.Notifications.Contracts.Authorization;

/// <summary>
/// Permission constants for the Notifications module. Permissions follow the
/// <c>Permissions.{Resource}.{Action}</c> shape per framework convention.
/// </summary>
public static class NotificationPermissions
{
    public static class Inbox
    {
        public const string Resource = "Notifications.Inbox";
        public const string View     = $"Permissions.{Resource}.View";
        public const string MarkRead = $"Permissions.{Resource}.MarkRead";
    }

    public static IReadOnlyList<GhaylPermission> All { get; } =
    [
        new("View Notifications",     ActionConstants.View, Inbox.Resource, IsBasic: true),
        new("Mark Notifications Read", "MarkRead",          Inbox.Resource, IsBasic: true),
    ];
}
