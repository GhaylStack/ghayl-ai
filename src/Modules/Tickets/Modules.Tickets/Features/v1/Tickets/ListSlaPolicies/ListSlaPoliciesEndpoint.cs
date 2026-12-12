using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mediator;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.ListSlaPolicies;

public static class ListSlaPoliciesEndpoint
{
    internal static RouteHandlerBuilder MapListSlaPoliciesEndpoint(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/tickets/sla/policies", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListSlaPoliciesQuery(), ct).ConfigureAwait(false)))
            .WithName("ListSlaPolicies").RequirePermission(TicketsPermissions.Tickets.ManageSla);
}
