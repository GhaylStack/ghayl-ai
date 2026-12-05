using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.GetUnit;

public static class GetUnitEndpoint
{
    internal static RouteHandlerBuilder MapGetUnitEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/units/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetUnitQuery(id), ct).ConfigureAwait(false)))
            .WithName("GetUnit").RequirePermission(OrganizationsPermissions.View);
}
