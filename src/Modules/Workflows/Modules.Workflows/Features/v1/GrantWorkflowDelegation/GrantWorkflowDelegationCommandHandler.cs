using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Workflows.Domain;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.GrantWorkflowDelegation;

public sealed class GrantWorkflowDelegationCommandHandler(WorkflowWriter writer) : ICommandHandler<GrantWorkflowDelegationCommand, Guid>
{
    public ValueTask<Guid> Handle(GrantWorkflowDelegationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.Access.RequireAsync(command.UnitId, P.Delegate, cancellationToken).ConfigureAwait(false);
            await writer.Access.RequireAsync(command.UnitId, P.Approve, cancellationToken).ConfigureAwait(false);
            if (command.DelegateId == writer.Access.Actor || command.Permission != P.Approve ||
                !await writer.Access.ActiveUserAsync(command.DelegateId, cancellationToken).ConfigureAwait(false))
                throw new ForbiddenException();
            if (command.EndsAt <= writer.Now || command.StartsAt >= command.EndsAt) throw WorkflowWriter.Conflict();
            var delegation = new WorkflowDelegation
            {
                TenantId = writer.Access.Tenant, UnitId = command.UnitId, GrantorId = writer.Access.Actor,
                DelegateId = command.DelegateId, Permission = command.Permission, StartsAt = command.StartsAt.ToUniversalTime(),
                EndsAt = command.EndsAt.ToUniversalTime()
            };
            db.Delegations.Add(delegation);
            return delegation.Id;
        }, cancellationToken);
    }
}
