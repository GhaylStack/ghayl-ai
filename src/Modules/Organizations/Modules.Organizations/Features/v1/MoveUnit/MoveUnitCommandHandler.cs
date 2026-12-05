using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.MoveUnit;

public sealed class MoveUnitCommandHandler(OrganizationWriter writer) : ICommandHandler<MoveUnitCommand, Guid>
{
    public ValueTask<Guid> Handle(MoveUnitCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.Access.RequireAdminAsync(P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            var unit = await writer.UnitAsync(command.Id, P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            if (command.ParentId is { } parent)
            {
                await writer.ActiveParentAsync(parent, cancellationToken).ConfigureAwait(false);
                Guid? ancestor = parent;
                while (ancestor.HasValue)
                {
                    if (ancestor == unit.Id) throw OrganizationErrors.Cycle();
                    ancestor = await db.Units.Where(u => u.Id == ancestor).Select(u => u.ParentId)
                        .SingleAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            if (unit.ParentId != command.ParentId)
            {
                writer.Record(unit.Id, "Moved", previousParent: unit.ParentId, newParent: command.ParentId);
                unit.ParentId = command.ParentId;
            }
            return unit.Id;
        }, cancellationToken);
    }
}
