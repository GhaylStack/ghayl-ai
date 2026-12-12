using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.ActivateWorkflowVersion;

public sealed class ActivateWorkflowVersionCommandHandler(WorkflowWriter writer) : ICommandHandler<ActivateWorkflowVersionCommand, Guid>
{
    public ValueTask<Guid> Handle(ActivateWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            var version = await db.Definitions.SingleOrDefaultAsync(d => d.Id == command.Id, cancellationToken).ConfigureAwait(false)
                ?? throw WorkflowWriter.Missing();
            await writer.Access.RequireAsync(version.UnitId, P.ManageDefinitions, cancellationToken).ConfigureAwait(false);
            if (version.Active) return version.Id;
            var previous = await db.Definitions.SingleOrDefaultAsync(d => d.FamilyId == version.FamilyId && d.Active, cancellationToken).ConfigureAwait(false);
            if (previous is not null)
            {
                previous.Active = false;
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            version.Active = true;
            return version.Id;
        }, cancellationToken);
    }
}
