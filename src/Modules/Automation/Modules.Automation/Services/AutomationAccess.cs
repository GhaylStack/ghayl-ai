using System.Globalization;
using System.Net;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Localization;
using GhaylAI.Modules.Identity.Contracts.Services;

namespace GhaylAI.Modules.Automation.Services;

public sealed class AutomationAccess(AutomationDbContext db, ICurrentUser caller, IUserPermissionService permissions)
{
    public Guid Actor => caller.GetUserId();
    public string RequireTenant() => caller.IsAuthenticated() && Actor != Guid.Empty && db.TenantInfo?.Id is { } tenant &&
        !string.IsNullOrWhiteSpace(tenant) && string.Equals(caller.GetTenant(), tenant, StringComparison.Ordinal)
            ? tenant : throw new ForbiddenException();

    public async Task RequireAsync(string permission, CancellationToken ct)
    {
        _ = RequireTenant();
        if (!await permissions.HasPermissionAsync(Actor.ToString("D", CultureInfo.InvariantCulture), permission, ct).ConfigureAwait(false))
            throw new ForbiddenException();
    }
}

internal static class AutomationErrors
{
    internal static CustomException Invalid(string code) => new CustomException(code, [], HttpStatusCode.BadRequest).Localized<AutomationResources>(code);
    internal static CustomException Conflict(string code) => new CustomException(code, [], HttpStatusCode.Conflict).Localized<AutomationResources>(code);
    internal static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Contains('\0', StringComparison.Ordinal))
            throw Invalid("automation_invalid_text");
        return value.Trim();
    }
}
