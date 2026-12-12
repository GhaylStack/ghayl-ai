using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowTasks;

public sealed class ListWorkflowTasksQueryHandler(WorkflowsDbContext db, WorkflowAccess access) : IQueryHandler<ListWorkflowTasksQuery, IReadOnlyList<WorkflowRequestDto>>
{
    public async ValueTask<IReadOnlyList<WorkflowRequestDto>> Handle(ListWorkflowTasksQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        _ = access.Tenant;
        var result = new List<WorkflowRequestDto>();
        var pending = await (from request in db.Requests.AsNoTracking() join path in db.Definitions.AsNoTracking()
            on request.VersionId equals path.Id where request.Status == "Pending" orderby request.Id
            select new { request, path }).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in pending)
            if (await access.ResolveAsync(access.Actor, row.request, WorkflowProjection.Definition(row.path), null, cancellationToken).ConfigureAwait(false) is not null)
                result.Add(WorkflowProjection.Request(row.request));
        return result;
    }
}
