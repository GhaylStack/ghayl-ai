using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.GetUnitHistory;

public sealed class GetUnitHistoryQueryHandler(OrganizationsDbContext db, OrganizationAccess access)
    : IQueryHandler<GetUnitHistoryQuery, List<ChangeDto>>
{
    public async ValueTask<List<ChangeDto>> Handle(GetUnitHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var units = await access.VisibleAsync(P.View, cancellationToken).ConfigureAwait(false);
        if (!await units.AnyAsync(u => u.Id == query.Id, cancellationToken).ConfigureAwait(false)) throw OrganizationErrors.Missing();
        return await db.History.Where(h => h.OrganizationUnitId == query.Id && units.Any(u => u.Id == h.OrganizationUnitId))
            .OrderByDescending(h => h.CreatedOnUtc).ThenByDescending(h => h.Id)
            .Select(h => new ChangeDto(h.Id, h.Action, null,
                units.Any(u => u.Id == h.PreviousParentId) ? h.PreviousParentId : null,
                units.Any(u => u.Id == h.NewParentId) ? h.NewParentId : null, h.CreatedOnUtc, h.CreatedBy))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
