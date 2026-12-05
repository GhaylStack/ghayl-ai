using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDefinitions;

public sealed class ListWorkflowDefinitionsQueryHandler(WorkflowsDbContext db, WorkflowAccess access) : IQueryHandler<ListWorkflowDefinitionsQuery, IReadOnlyList<DefinitionVersionDto>>
{
    public async ValueTask<IReadOnlyList<DefinitionVersionDto>> Handle(ListWorkflowDefinitionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        _ = access.Tenant;
        var result = new List<DefinitionVersionDto>();
        foreach (var path in await db.Definitions.AsNoTracking().OrderBy(d => d.Name).ThenByDescending(d => d.Version).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await access.HasAsync(access.Actor, path.UnitId, P.ManageDefinitions, cancellationToken).ConfigureAwait(false) ||
                (path.Active && await access.HasAsync(access.Actor, path.UnitId, P.Request, cancellationToken).ConfigureAwait(false)))
                result.Add(WorkflowProjection.Definition(path));
        }
        return result;
    }
}
