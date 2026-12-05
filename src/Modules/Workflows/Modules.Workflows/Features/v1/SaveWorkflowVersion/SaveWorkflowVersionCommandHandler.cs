using System.Text.Json;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Workflows.Domain;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features.v1.SaveWorkflowVersion;

public sealed class SaveWorkflowVersionCommandHandler(WorkflowWriter writer, IOrganizationParticipants organizations, IRoleService roles) : ICommandHandler<SaveWorkflowVersionCommand, Guid>
{
    public ValueTask<Guid> Handle(SaveWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.Access.RequireAsync(command.UnitId, P.ManageDefinitions, cancellationToken).ConfigureAwait(false);
            Guid family = command.FamilyId ?? Guid.CreateVersion7();
            var last = await db.Definitions.Where(d => d.FamilyId == family).OrderByDescending(d => d.Version)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (command.FamilyId.HasValue && last?.UnitId != command.UnitId) throw WorkflowWriter.Missing();
            foreach (var step in command.Steps)
            {
                bool exists = step.AssigneeKind switch
                {
                    "User" => await writer.Access.ActiveUserAsync(step.TargetId, cancellationToken).ConfigureAwait(false),
                    "Unit" => await organizations.IsActiveUnitAsync(step.TargetId, cancellationToken).ConfigureAwait(false),
                    "Role" => await roles.GetRoleAsync(step.TargetId.ToString(), cancellationToken).ConfigureAwait(false) is not null,
                    _ => false
                };
                if (!exists) throw WorkflowWriter.Missing();
            }
            var version = new WorkflowDefinition
            {
                TenantId = writer.Access.Tenant, FamilyId = family, Version = (last?.Version ?? 0) + 1,
                UnitId = command.UnitId, Name = command.Name.Trim(), PreventSelfApproval = command.PreventSelfApproval,
                StepsJson = JsonSerializer.Serialize(command.Steps)
            };
            db.Definitions.Add(version);
            return version.Id;
        }, cancellationToken);
    }
}
