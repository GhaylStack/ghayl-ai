using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.GetScopeGrants;

public static class GetScopeGrantsEndpoint
{
    internal static RouteHandlerBuilder MapGetScopeGrantsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/units/{id:guid}/grants", async (Guid id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetScopeGrantsQuery(id), ct).ConfigureAwait(false)))
            .WithName("GetScopeGrants").RequirePermission(OrganizationsPermissions.ManageGrants);
}
