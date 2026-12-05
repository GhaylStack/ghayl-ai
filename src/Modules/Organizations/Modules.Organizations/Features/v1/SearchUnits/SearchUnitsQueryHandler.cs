using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.SearchUnits;

public sealed class SearchUnitsQueryHandler(OrganizationAccess access)
    : IQueryHandler<SearchUnitsQuery, UnitPage>
{
    public async ValueTask<UnitPage> Handle(SearchUnitsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var visible = await access.VisibleAsync(P.View, cancellationToken).ConfigureAwait(false);
        var units = visible;
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string term = query.Search.Trim();
            units = units.Where(u => u.Name.Contains(term) || u.Code.Contains(term) ||
                (u.ArabicName != null && u.ArabicName.Contains(term)));
        }
        if (query.TypeId is { } type) units = units.Where(u => u.TypeId == type);
        if (query.IsActive is { } active) units = units.Where(u => u.IsActive == active);
        int count = await units.CountAsync(cancellationToken).ConfigureAwait(false);
        var page = units.OrderBy(u => u.SortOrder).ThenBy(u => u.Name).ThenBy(u => u.Id)
            .Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize);
        var items = await UnitProjection.Select(page, visible).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new UnitPage(items, count);
    }
}
