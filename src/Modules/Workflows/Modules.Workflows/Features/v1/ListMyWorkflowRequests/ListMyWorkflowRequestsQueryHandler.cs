using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.ListMyWorkflowRequests;

public sealed class ListMyWorkflowRequestsQueryHandler(WorkflowsDbContext db, WorkflowAccess access) : IQueryHandler<ListMyWorkflowRequestsQuery, IReadOnlyList<WorkflowRequestDto>>
{
    public async ValueTask<IReadOnlyList<WorkflowRequestDto>> Handle(ListMyWorkflowRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        _ = access.Tenant;
        var result = new List<WorkflowRequestDto>();
        foreach (var request in await db.Requests.AsNoTracking().Where(r => r.RequesterId == access.Actor)
            .OrderByDescending(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            if (await access.OwnerAsync(request, cancellationToken).ConfigureAwait(false)) result.Add(WorkflowProjection.Request(request));
        return result;
    }
}
