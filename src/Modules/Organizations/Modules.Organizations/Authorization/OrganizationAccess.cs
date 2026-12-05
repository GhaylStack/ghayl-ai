using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Data;
using GhaylAI.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Organizations.Authorization;

public sealed class OrganizationAccess(
    OrganizationsDbContext db, ICurrentUser caller, IUserPermissionService permissions,
    IUserRoleService roles, TimeProvider clock, IEnumerable<IOrganizationScopePermissions> scopeProviders) : IOrganizationAccess, IOrganizationParticipants, IOrganizationDuty
{
    internal bool CanScope(string permission) => OrganizationsPermissions.CanScope(permission, scopeProviders);

    internal Guid Actor => caller.GetUserId();

    internal string RequireTenant()
    {
        string? tenant = db.TenantInfo?.Id;
        if (string.IsNullOrEmpty(tenant) || !caller.IsAuthenticated() || caller.GetTenant() != tenant)
            throw new ForbiddenException();
        return tenant;
    }

    internal async Task RequireAsync(string permission, CancellationToken ct)
    {
        _ = RequireTenant();
        if (!await permissions.HasPermissionAsync(Actor.ToString(), permission, ct).ConfigureAwait(false))
            throw new ForbiddenException();
    }

    internal async Task RequireAdminAsync(string permission, CancellationToken ct)
    {
        await RequireAsync(permission, ct).ConfigureAwait(false);
        if (!await IsTenantAdminAsync(ct).ConfigureAwait(false))
            throw new ForbiddenException();
    }

    internal async Task<bool> IsTenantAdminAsync(CancellationToken ct)
    {
        if (!await permissions.HasPermissionAsync(Actor.ToString(), OrganizationsPermissions.AccessAll, ct).ConfigureAwait(false))
            return false;
        var currentRoles = await roles.GetUserRolesAsync(Actor.ToString(), ct).ConfigureAwait(false);
        return currentRoles.Any(r => r.Enabled && r.RoleName == RoleConstants.Admin);
    }

    internal async Task<IQueryable<OrganizationUnit>> VisibleAsync(string permission, CancellationToken ct)
    {
        await RequireAsync(permission, ct).ConfigureAwait(false);
        if (!CanScope(permission)) throw new ForbiddenException();
        return await AllowedUnitsAsync(RequireTenant(), Actor, permission, ct).ConfigureAwait(false);
    }

    private async Task<IQueryable<OrganizationUnit>> AllowedUnitsAsync(string tenant, Guid subject, string permission, CancellationToken ct)
    {
        if (await permissions.HasPermissionAsync(subject.ToString(), OrganizationsPermissions.AccessAll, ct).ConfigureAwait(false))
            return db.Units;

        // Keep the live grant, descendant walk and consuming list/detail filter in one SQL statement.
        var now = clock.GetUtcNow();
        var ids = db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE scope("Id", descend) AS (
                SELECT g."OrganizationUnitId", g."IncludeDescendants"
                FROM organizations."Grants" g
                WHERE g."TenantId" = {tenant} AND g."UserId" = {subject} AND g."Permission" = {permission}
                  AND g."RevokedOnUtc" IS NULL AND g."ValidFromUtc" <= {now}
                  AND (g."ValidUntilUtc" IS NULL OR g."ValidUntilUtc" > {now})
                UNION
                SELECT u."Id", TRUE FROM organizations."Units" u JOIN scope s ON u."ParentId" = s."Id"
                WHERE u."TenantId" = {tenant} AND s.descend
            )
            SELECT "Id" AS "Value" FROM scope
            """);
        return db.Units.Where(u => ids.Contains(u.Id));
    }

    public async Task<IReadOnlyList<ScopedOrganizationUnit>> ListActiveUnitsAsync(string permission, CancellationToken cancellationToken = default)
    {
        var units = await VisibleAsync(permission, cancellationToken).ConfigureAwait(false);
        return await units.Where(u => u.IsActive).OrderBy(u => u.Name).ThenBy(u => u.Id)
            .Select(u => new ScopedOrganizationUnit(u.Id, u.Name, u.ArabicName)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> CanAccessAsync(Guid unitId, string permission, CancellationToken cancellationToken = default) =>
        HasScopeAsync(Actor, unitId, permission, cancellationToken);

    public async Task<bool> HasScopeAsync(Guid subject, Guid unitId, string permission, CancellationToken cancellationToken = default)
    {
        if (!CanScope(permission) || !caller.IsAuthenticated() || db.TenantInfo?.Id is null ||
            caller.GetTenant() != db.TenantInfo.Id ||
            !await permissions.HasPermissionAsync(subject.ToString(), permission, cancellationToken).ConfigureAwait(false))
            return false;
        var units = await AllowedUnitsAsync(RequireTenant(), subject, permission, cancellationToken).ConfigureAwait(false);
        return await units.AnyAsync(x => x.Id == unitId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsEligibleAsync(string tenantId, Guid userId, Guid unitId, string permission, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || db.TenantInfo?.Id != tenantId || !CanScope(permission) ||
            !await permissions.HasPermissionAsync(userId.ToString(), permission, cancellationToken).ConfigureAwait(false))
            return false;
        var units = await AllowedUnitsAsync(tenantId, userId, permission, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return await units.AnyAsync(u => u.Id == unitId && u.IsActive && db.Memberships.Any(m => m.OrganizationUnitId == u.Id &&
            m.UserId == userId && m.EndedOnUtc == null && m.ValidFromUtc <= now && (m.ValidUntilUtc == null || m.ValidUntilUtc > now)), cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsActiveMemberAsync(Guid subject, Guid unitId, CancellationToken cancellationToken = default)
    {
        _ = RequireTenant();
        var now = clock.GetUtcNow();
        return db.Memberships.AnyAsync(m => m.UserId == subject && m.OrganizationUnitId == unitId &&
            m.ValidFromUtc <= now && (m.ValidUntilUtc == null || m.ValidUntilUtc > now) && m.EndedOnUtc == null &&
            db.Units.Any(u => u.Id == unitId && u.IsActive), cancellationToken);
    }

    public Task<bool> IsActiveUnitAsync(Guid unitId, CancellationToken cancellationToken = default)
    {
        _ = RequireTenant();
        return db.Units.AnyAsync(u => u.Id == unitId && u.IsActive, cancellationToken);
    }
}
