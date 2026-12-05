using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.UpdateUnit;

public sealed class UpdateUnitCommandHandler(OrganizationWriter writer) : ICommandHandler<UpdateUnitCommand, Guid>
{
    public ValueTask<Guid> Handle(UpdateUnitCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var unit = await writer.UnitAsync(command.Id, P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            await writer.CheckFieldsAsync(unit.Id, command.TypeId, command.Code, cancellationToken).ConfigureAwait(false);
            unit.Code = command.Code.Trim();
            unit.Name = command.Name.Trim();
            unit.ArabicName = command.ArabicName?.Trim();
            unit.Description = command.Description?.Trim();
            unit.SortOrder = command.SortOrder;
            unit.TypeId = command.TypeId;
            writer.Record(unit.Id, "Updated");
            return unit.Id;
        }, cancellationToken);
    }
}
