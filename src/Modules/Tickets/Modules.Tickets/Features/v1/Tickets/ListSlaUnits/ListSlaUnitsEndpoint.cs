using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mediator;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.ListSlaUnits;

public static class ListSlaUnitsEndpoint
{
    internal static RouteHandlerBuilder MapListSlaUnitsEndpoint(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/tickets/sla/units", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListSlaUnitsQuery(), ct).ConfigureAwait(false)))
            .WithName("ListSlaUnits").RequirePermission(TicketsPermissions.Tickets.ManageSla);
}
