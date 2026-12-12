using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using Mediator;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.ListSlaUnits;

public sealed class ListSlaUnitsQueryHandler(IOrganizationParticipants organizations) : IQueryHandler<ListSlaUnitsQuery, IReadOnlyList<SlaUnitDto>>
{
    public async ValueTask<IReadOnlyList<SlaUnitDto>> Handle(ListSlaUnitsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var units = await organizations.ListActiveUnitsAsync(TicketsPermissions.Tickets.View, cancellationToken).ConfigureAwait(false);
        return units.Select(unit => new SlaUnitDto(unit.Id, unit.Name, unit.ArabicName)).ToList();
    }
}
