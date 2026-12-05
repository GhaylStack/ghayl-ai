using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDelegations;

public sealed class ListWorkflowDelegationsQueryHandler(WorkflowsDbContext db, WorkflowAccess access) : IQueryHandler<ListWorkflowDelegationsQuery, IReadOnlyList<WorkflowDelegationDto>>
{
    public async ValueTask<IReadOnlyList<WorkflowDelegationDto>> Handle(ListWorkflowDelegationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        _ = access.Tenant;
        var result = new List<WorkflowDelegationDto>();
        var grants = await db.Delegations.AsNoTracking().Where(d => d.GrantorId == access.Actor || d.DelegateId == access.Actor)
            .OrderByDescending(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var d in grants)
        {
            bool visible = d.GrantorId == access.Actor
                ? await access.HasAsync(access.Actor, d.UnitId, P.Delegate, cancellationToken).ConfigureAwait(false)
                : await access.ActiveUserAsync(access.Actor, cancellationToken).ConfigureAwait(false);
            if (visible)
                result.Add(new WorkflowDelegationDto(d.Id, d.UnitId, d.GrantorId, d.DelegateId, d.Permission, d.StartsAt, d.EndsAt, d.RevokedAt));
        }
        return result;
    }
}
