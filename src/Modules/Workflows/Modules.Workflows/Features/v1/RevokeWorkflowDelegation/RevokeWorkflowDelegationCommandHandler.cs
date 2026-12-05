using GhaylAI.Framework.Core.Exceptions;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.RevokeWorkflowDelegation;

public sealed class RevokeWorkflowDelegationCommandHandler(WorkflowWriter writer) : ICommandHandler<RevokeWorkflowDelegationCommand, Guid>
{
    public ValueTask<Guid> Handle(RevokeWorkflowDelegationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            var grant = await db.Delegations.SingleOrDefaultAsync(d => d.Id == command.Id, cancellationToken).ConfigureAwait(false)
                ?? throw WorkflowWriter.Missing();
            await writer.Access.RequireAsync(grant.UnitId, P.Delegate, cancellationToken).ConfigureAwait(false);
            if (grant.GrantorId != writer.Access.Actor) throw new ForbiddenException();
            grant.RevokedAt ??= writer.Now;
            return grant.Id;
        }, cancellationToken);
    }
}
