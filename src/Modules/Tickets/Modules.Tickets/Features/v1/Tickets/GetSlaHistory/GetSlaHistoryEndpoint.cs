using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mediator;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.GetSlaHistory;

public static class GetSlaHistoryEndpoint
{
    internal static RouteHandlerBuilder MapGetSlaHistoryEndpoint(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/tickets/{ticketId:guid}/sla/history", async (Guid ticketId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetSlaHistoryQuery(ticketId), ct).ConfigureAwait(false)))
            .WithName("GetSlaHistory").RequirePermission(TicketsPermissions.Tickets.View);
}
