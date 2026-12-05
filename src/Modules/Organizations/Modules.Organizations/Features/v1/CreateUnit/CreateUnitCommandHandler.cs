using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Domain;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.CreateUnit;

public sealed class CreateUnitCommandHandler(OrganizationWriter writer) : ICommandHandler<CreateUnitCommand, Guid>
{
    public ValueTask<Guid> Handle(CreateUnitCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            if (command.ParentId is { } parent)
                await writer.ActiveParentAsync(parent, cancellationToken).ConfigureAwait(false);
            else
                await writer.Access.RequireAdminAsync(P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            await writer.CheckFieldsAsync(null, command.TypeId, command.Code, cancellationToken).ConfigureAwait(false);
            var unit = new OrganizationUnit
            {
                TenantId = writer.Access.RequireTenant(), TypeId = command.TypeId, ParentId = command.ParentId,
                Code = command.Code.Trim(), Name = command.Name.Trim(), ArabicName = command.ArabicName?.Trim(),
                Description = command.Description?.Trim(), SortOrder = command.SortOrder, IsActive = true
            };
            db.Units.Add(unit);
            writer.Record(unit.Id, "Created", newParent: unit.ParentId);
            return unit.Id;
        }, cancellationToken);
    }
}
