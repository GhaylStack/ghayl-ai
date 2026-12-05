using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.GetWorkflowRequest;

public sealed class GetWorkflowRequestQueryHandler(WorkflowsDbContext db, WorkflowAccess access) : IQueryHandler<GetWorkflowRequestQuery, WorkflowDetailsDto>
{
    public async ValueTask<WorkflowDetailsDto> Handle(GetWorkflowRequestQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        _ = access.Tenant;
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == query.Id, cancellationToken).ConfigureAwait(false);
        if (request is null || !await access.CanReadAsync(request, cancellationToken).ConfigureAwait(false)) throw WorkflowWriter.Missing();
        var version = WorkflowProjection.Definition(await db.Definitions.AsNoTracking().SingleAsync(d => d.Id == request.VersionId, cancellationToken).ConfigureAwait(false));
        var history = await db.Decisions.AsNoTracking().Where(d => d.RequestId == request.Id).OrderBy(d => d.Revision)
            .Select(d => new WorkflowDecisionDto(d.Revision, d.Action, d.Status, d.Step, d.ActorId, d.GrantorId, d.DelegationId, d.Comment, d.At))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var files = await db.Attachments.Where(a => a.RequestId == request.Id).OrderBy(a => a.Id).Select(a => a.FileId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WorkflowDetailsDto(WorkflowProjection.Request(request), version, history, files,
            await access.ResolveAsync(access.Actor, request, version, null, cancellationToken).ConfigureAwait(false) is not null,
            await access.OwnerAsync(request, cancellationToken).ConfigureAwait(false));
    }
}
