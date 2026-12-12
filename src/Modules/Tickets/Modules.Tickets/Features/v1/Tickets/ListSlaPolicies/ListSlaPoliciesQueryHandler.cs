using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Data;
using GhaylAI.Modules.Tickets.Sla;
using Microsoft.EntityFrameworkCore;
using Mediator;
using GhaylAI.Modules.Tickets.Contracts.Dtos;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.ListSlaPolicies;

public sealed class ListSlaPoliciesQueryHandler(TicketServiceLevels sla, TicketsDbContext db) : IQueryHandler<ListSlaPoliciesQuery, IReadOnlyList<SlaPolicyDto>>
{
    public async ValueTask<IReadOnlyList<SlaPolicyDto>> Handle(ListSlaPoliciesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var units = await sla.UnitsAsync(cancellationToken).ConfigureAwait(false);
        return await db.SlaPolicies.AsNoTracking().Where(p => units.Contains(p.UnitId)).OrderBy(p => p.Category)
            .ThenBy(p => p.Priority).ThenByDescending(p => p.Version).Select(p => new SlaPolicyDto(p.Id, p.Category, p.Priority,
                p.Name, p.Version, p.Current, p.Active, p.FirstResponseMinutes, p.ResolutionMinutes, p.UnitId, p.Escalate, p.FallbackUserId,
                p.ChangedBy, p.ChangedAtUtc)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
