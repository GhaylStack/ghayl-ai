using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Domain;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.SaveUnitType;

public sealed class SaveUnitTypeCommandHandler(OrganizationWriter writer) : ICommandHandler<SaveUnitTypeCommand, Guid>
{
    public ValueTask<Guid> Handle(SaveUnitTypeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.Access.RequireAdminAsync(P.ManageHierarchy, cancellationToken).ConfigureAwait(false);
            var name = command.Name.Trim();
            if (await db.UnitTypes.AnyAsync(t => t.Name == name && t.Id != command.Id, cancellationToken).ConfigureAwait(false))
                throw OrganizationErrors.Duplicate();
            var type = command.Id is { } id
                ? await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken).ConfigureAwait(false) ?? throw OrganizationErrors.Missing()
                : db.UnitTypes.Add(new OrganizationUnitType { TenantId = writer.Access.RequireTenant() }).Entity;
            type.Name = name;
            type.ArabicName = command.ArabicName?.Trim();
            return type.Id;
        }, cancellationToken);
    }
}
