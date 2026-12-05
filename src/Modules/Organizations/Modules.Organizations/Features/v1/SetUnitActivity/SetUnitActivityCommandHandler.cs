using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.SetUnitActivity;

public sealed class SetUnitActivityCommandHandler(OrganizationWriter writer) : ICommandHandler<SetUnitActivityCommand, Guid>
{
    public ValueTask<Guid> Handle(SetUnitActivityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            var unit = await writer.UnitAsync(command.Id, P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            if (unit.IsActive == command.IsActive) return unit.Id;
            var now = writer.Now;
            if (!command.IsActive &&
                (await db.Units.AnyAsync(u => u.ParentId == unit.Id && u.IsActive, cancellationToken).ConfigureAwait(false) ||
                 await db.Memberships.AnyAsync(m => m.OrganizationUnitId == unit.Id && m.EndedOnUtc == null &&
                     (m.ValidUntilUtc == null || m.ValidUntilUtc > now), cancellationToken).ConfigureAwait(false) ||
                 await writer.HasGrantDependencyAsync(unit.Id, cancellationToken).ConfigureAwait(false)))
                throw OrganizationErrors.Dependencies();
            if (command.IsActive && unit.ParentId is { } parent &&
                !await db.Units.AnyAsync(u => u.Id == parent && u.IsActive, cancellationToken).ConfigureAwait(false))
                throw OrganizationErrors.Inactive();
            unit.IsActive = command.IsActive;
            writer.Record(unit.Id, command.IsActive ? "Activated" : "Deactivated");
            return unit.Id;
        }, cancellationToken);
    }
}
