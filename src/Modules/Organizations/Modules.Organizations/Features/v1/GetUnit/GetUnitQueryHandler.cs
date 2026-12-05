using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.GetUnit;

public sealed class GetUnitQueryHandler(OrganizationAccess access)
    : IQueryHandler<GetUnitQuery, UnitDto>
{
    public async ValueTask<UnitDto> Handle(GetUnitQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var units = await access.VisibleAsync(P.View, cancellationToken).ConfigureAwait(false);
        return await UnitProjection.Select(units.Where(u => u.Id == query.Id), units)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw OrganizationErrors.Missing();
    }
}
