using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Data;
using GhaylAI.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Organizations.Features;

public sealed class OrganizationWriter(
    OrganizationsDbContext db, OrganizationAccess access, IUserProfileService profiles,
    IUserPermissionService permissions, TimeProvider clock)
{
    internal OrganizationsDbContext Db => db;
    internal OrganizationAccess Access => access;
    internal DateTimeOffset Now => clock.GetUtcNow();

    internal async ValueTask<Guid> WriteAsync(Func<Task<Guid>> change, CancellationToken ct)
    {
        string tenant = access.RequireTenant();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        // All edits that can change ancestry, effective scope or dependencies share this lock.
        // Read Committed gives the waiting writer a fresh view after the previous writer commits.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({tenant}, 4104))", ct).ConfigureAwait(false);
        Guid id = await change().ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return id;
    }

    internal async Task<OrganizationUnit> UnitAsync(Guid id, string permission, CancellationToken ct)
    {
        var units = await access.VisibleAsync(permission, ct).ConfigureAwait(false);
        return await units.SingleOrDefaultAsync(u => u.Id == id, ct).ConfigureAwait(false)
            ?? throw OrganizationErrors.Missing();
    }

    internal async Task ActiveParentAsync(Guid id, CancellationToken ct)
    {
        var parent = await UnitAsync(id, OrganizationsPermissions.ManageHierarchy, ct).ConfigureAwait(false);
        if (!parent.IsActive) throw OrganizationErrors.Inactive();
    }

    internal async Task<bool> HasGrantDependencyAsync(Guid id, CancellationToken ct)
    {
        string tenant = access.RequireTenant();
        var now = Now;
        // A grant on an ancestor applies here only when the grant includes descendants.
        var ancestors = db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE ancestors("Id", "ParentId") AS (
                SELECT u."Id", u."ParentId" FROM organizations."Units" u
                WHERE u."TenantId" = {tenant} AND u."Id" = {id}
                UNION
                SELECT p."Id", p."ParentId" FROM organizations."Units" p
                JOIN ancestors a ON p."Id" = a."ParentId" WHERE p."TenantId" = {tenant}
            )
            SELECT "Id" AS "Value" FROM ancestors
            """);
        return await db.Grants.AnyAsync(g => g.RevokedOnUtc == null &&
            (g.ValidUntilUtc == null || g.ValidUntilUtc > now) &&
            (g.OrganizationUnitId == id || (g.IncludeDescendants && ancestors.Contains(g.OrganizationUnitId))),
            ct).ConfigureAwait(false);
    }

    internal async Task CheckFieldsAsync(Guid? id, Guid typeId, string code, CancellationToken ct)
    {
        if (!await db.UnitTypes.AnyAsync(t => t.Id == typeId, ct).ConfigureAwait(false))
            throw OrganizationErrors.Missing();
        if (await db.Units.AnyAsync(u => u.Id != id && u.Code == code.Trim(), ct).ConfigureAwait(false))
            throw OrganizationErrors.Duplicate();
    }

    internal async Task CheckUserAsync(Guid user, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(user.ToString(), ct).ConfigureAwait(false);
        if (!profile.IsActive) throw OrganizationErrors.Inactive();
    }

    internal async Task CheckGrantAsync(Guid user, string permission, CancellationToken ct)
    {
        await access.RequireAdminAsync(OrganizationsPermissions.ManageGrants, ct).ConfigureAwait(false);
        if (access.Actor == user || !access.CanScope(permission)) throw new ForbiddenException();
        await access.RequireAsync(permission, ct).ConfigureAwait(false);
        await CheckUserAsync(user, ct).ConfigureAwait(false);
        if (!await permissions.HasPermissionAsync(user.ToString(), permission, ct).ConfigureAwait(false))
            throw new ForbiddenException();
    }

    internal void Record(Guid id, string action, Guid? subject = null, Guid? previousParent = null, Guid? newParent = null) =>
        db.History.Add(new OrganizationChange
        {
            TenantId = access.RequireTenant(), OrganizationUnitId = id, Action = action,
            SubjectId = subject, PreviousParentId = previousParent, NewParentId = newParent
        });
}
