using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mediator;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.GetSlaMetrics;

public static class GetSlaMetricsEndpoint
{
    internal static RouteHandlerBuilder MapGetSlaMetricsEndpoint(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/tickets/sla/metrics", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetSlaMetricsQuery(), ct).ConfigureAwait(false)))
            .WithName("GetSlaMetrics").RequirePermission(TicketsPermissions.Tickets.View);
}
