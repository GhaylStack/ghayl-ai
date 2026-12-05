using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.RevokeScopeGrant;

public sealed class RevokeScopeGrantCommandHandler(OrganizationWriter writer) : ICommandHandler<RevokeScopeGrantCommand, Guid>
{
    public ValueTask<Guid> Handle(RevokeScopeGrantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            await writer.Access.RequireAdminAsync(P.ManageGrants, cancellationToken).ConfigureAwait(false);
            var grant = await db.Grants.SingleOrDefaultAsync(g => g.Id == command.RecordId &&
                g.OrganizationUnitId == command.Id, cancellationToken).ConfigureAwait(false) ?? throw OrganizationErrors.Missing();
            if (grant.RevokedOnUtc is null)
            {
                grant.RevokedOnUtc = writer.Now;
                writer.Record(command.Id, "GrantRevoked", grant.UserId);
            }
            return grant.Id;
        }, cancellationToken);
    }
}
