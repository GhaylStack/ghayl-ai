using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using GhaylAI.Modules.Workflows.Domain;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace GhaylAI.Modules.Workflows.Features;

public sealed class WorkflowAccess(WorkflowsDbContext db, ICurrentUser caller, IOrganizationParticipants organizations,
    IUserProfileService profiles, IUserRoleService roles, TimeProvider clock)
{
    internal Guid Actor => caller.GetUserId();
    internal string Tenant => caller.IsAuthenticated() && db.TenantInfo?.Id is { } id && caller.GetTenant() == id
        ? id : throw new ForbiddenException();

    internal async Task<bool> ActiveUserAsync(Guid id, CancellationToken ct)
    {
        _ = Tenant;
        try
        {
            var profile = await profiles.GetAsync(id.ToString(), ct).ConfigureAwait(false);
            return profile.IsActive;
        }
        catch (NotFoundException)
        {
            return false;
        }
    }

    internal async Task<bool> HasAsync(Guid user, Guid unit, string permission, CancellationToken ct) =>
        await ActiveUserAsync(user, ct).ConfigureAwait(false) &&
        await organizations.IsActiveUnitAsync(unit, ct).ConfigureAwait(false) &&
        await organizations.HasScopeAsync(user, unit, permission, ct).ConfigureAwait(false);

    internal async Task RequireAsync(Guid unit, string permission, CancellationToken ct)
    {
        if (!await HasAsync(Actor, unit, permission, ct).ConfigureAwait(false))
            throw new ForbiddenException();
    }

    private async Task<bool> AssignedAsync(Guid user, ApprovalStep step, CancellationToken ct) =>
        step.AssigneeKind switch
        {
            "User" => step.TargetId == user,
            "Unit" => await organizations.IsActiveMemberAsync(user, step.TargetId, ct).ConfigureAwait(false),
            "Role" => (await roles.GetUserRolesAsync(user.ToString(), ct).ConfigureAwait(false))
                .Any(r => r.Enabled && r.RoleId == step.TargetId.ToString()),
            _ => false
        };

    // A null result means ineligible. A direct assignment has no delegation or grantor.
    internal async Task<Authority?> ResolveAsync(Guid user, WorkflowRequest request, DefinitionVersionDto path,
        Guid? delegationId, CancellationToken ct)
    {
        if (request.Status != "Pending" || (path.PreventSelfApproval && user == request.RequesterId) ||
            !await ActiveUserAsync(user, ct).ConfigureAwait(false))
            return null;
        var step = path.Steps[request.Step];
        if (delegationId is null && await organizations.HasScopeAsync(user, request.UnitId, P.Approve, ct).ConfigureAwait(false) &&
            await organizations.IsActiveUnitAsync(request.UnitId, ct).ConfigureAwait(false) &&
            await AssignedAsync(user, step, ct).ConfigureAwait(false))
            return new Authority(null, null);
        var now = clock.GetUtcNow();
        var grants = await db.Delegations.AsNoTracking().Where(d => d.DelegateId == user && d.UnitId == request.UnitId &&
            d.Permission == P.Approve && d.RevokedAt == null && d.StartsAt <= now && d.EndsAt > now &&
            (delegationId == null || d.Id == delegationId)).OrderBy(d => d.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var grant in grants)
        {
            if (await EligibleGrantorAsync(grant, request, path, request.Step, ct).ConfigureAwait(false))
                return new Authority(grant.GrantorId, grant.Id);
        }

        return null;
    }

    private async Task<bool> EligibleGrantorAsync(WorkflowDelegation grant, WorkflowRequest request, DefinitionVersionDto path,
        int step, CancellationToken ct) =>
        (!path.PreventSelfApproval || grant.GrantorId != request.RequesterId) &&
        await HasAsync(grant.GrantorId, request.UnitId, P.Delegate, ct).ConfigureAwait(false) &&
        await HasAsync(grant.GrantorId, request.UnitId, P.Approve, ct).ConfigureAwait(false) &&
        await AssignedAsync(grant.GrantorId, path.Steps[step], ct).ConfigureAwait(false);

    internal async Task<bool> OwnerAsync(WorkflowRequest request, CancellationToken ct) =>
        request.RequesterId == Actor && await HasAsync(Actor, request.UnitId, P.Request, ct).ConfigureAwait(false);

    internal async Task<bool> CanReadAsync(WorkflowRequest request, CancellationToken ct)
    {
        if (await OwnerAsync(request, ct).ConfigureAwait(false)) return true;
        var path = WorkflowProjection.Definition(await db.Definitions.SingleAsync(d => d.Id == request.VersionId, ct).ConfigureAwait(false));
        if (await ResolveAsync(Actor, request, path, null, ct).ConfigureAwait(false) is not null)
            return true;
        if (await HasAsync(Actor, request.UnitId, P.Approve, ct).ConfigureAwait(false) &&
            await db.Decisions.AnyAsync(d => d.RequestId == request.Id && (d.ActorId == Actor || d.GrantorId == Actor) &&
                (d.Action == "Approve" || d.Action == "Reject" || d.Action == "Return"), ct).ConfigureAwait(false))
            return true;
        if (!await ActiveUserAsync(Actor, ct).ConfigureAwait(false)) return false;

        var now = clock.GetUtcNow();
        var prior = await (from decision in db.Decisions.AsNoTracking()
            join grant in db.Delegations.AsNoTracking() on decision.DelegationId equals grant.Id
            where decision.RequestId == request.Id && decision.ActorId == Actor && grant.DelegateId == Actor &&
                grant.UnitId == request.UnitId && grant.Permission == P.Approve && grant.RevokedAt == null &&
                grant.StartsAt <= now && grant.EndsAt > now
            select new { grant, decision.Step }).ToListAsync(ct).ConfigureAwait(false);
        foreach (var row in prior)
            if (await EligibleGrantorAsync(row.grant, request, path, row.Step, ct).ConfigureAwait(false)) return true;
        return false;
    }

    internal sealed record Authority(Guid? Grantor, Guid? Delegation);
}
