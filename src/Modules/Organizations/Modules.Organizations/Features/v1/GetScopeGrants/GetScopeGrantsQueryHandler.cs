using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.GetScopeGrants;

public sealed class GetScopeGrantsQueryHandler(OrganizationsDbContext db, OrganizationAccess access)
    : IQueryHandler<GetScopeGrantsQuery, List<GrantDto>>
{
    public async ValueTask<List<GrantDto>> Handle(GetScopeGrantsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await access.RequireAdminAsync(P.ManageGrants, cancellationToken).ConfigureAwait(false);
        if (!await db.Units.AnyAsync(u => u.Id == query.Id, cancellationToken).ConfigureAwait(false)) throw OrganizationErrors.Missing();
        return await db.Grants.Where(g => g.OrganizationUnitId == query.Id).OrderByDescending(g => g.ValidFromUtc)
            .Select(g => new GrantDto(g.Id, g.UserId, g.Permission, g.IncludeDescendants,
                g.ValidFromUtc, g.ValidUntilUtc, g.RevokedOnUtc)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
