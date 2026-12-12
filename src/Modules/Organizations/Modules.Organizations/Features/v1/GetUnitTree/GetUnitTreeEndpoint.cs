using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.GetUnitTree;

public static class GetUnitTreeEndpoint
{
    internal static RouteHandlerBuilder MapGetUnitTreeEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/units/tree", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetUnitTreeQuery(), ct).ConfigureAwait(false)))
            .WithName("GetUnitTree").RequirePermission(OrganizationsPermissions.View);
}
