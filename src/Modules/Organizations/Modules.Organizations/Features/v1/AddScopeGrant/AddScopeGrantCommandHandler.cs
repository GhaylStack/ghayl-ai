using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Domain;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Organizations.Features.v1.AddScopeGrant;

public sealed class AddScopeGrantCommandHandler(OrganizationWriter writer) : ICommandHandler<AddScopeGrantCommand, Guid>
{
    public ValueTask<Guid> Handle(AddScopeGrantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.CheckGrantAsync(command.UserId, command.Permission, cancellationToken).ConfigureAwait(false);
            var unit = await db.Units.SingleOrDefaultAsync(u => u.Id == command.Id, cancellationToken).ConfigureAwait(false)
                ?? throw OrganizationErrors.Missing();
            if (!unit.IsActive) throw OrganizationErrors.Inactive();
            var grant = new OrganizationScopeGrant
            {
                TenantId = writer.Access.RequireTenant(), OrganizationUnitId = unit.Id, UserId = command.UserId,
                Permission = command.Permission, IncludeDescendants = command.IncludeDescendants,
                ValidFromUtc = command.ValidFromUtc.ToUniversalTime(), ValidUntilUtc = command.ValidUntilUtc?.ToUniversalTime()
            };
            db.Grants.Add(grant);
            writer.Record(unit.Id, "GrantAdded", grant.UserId);
            return grant.Id;
        }, cancellationToken);
    }
}
