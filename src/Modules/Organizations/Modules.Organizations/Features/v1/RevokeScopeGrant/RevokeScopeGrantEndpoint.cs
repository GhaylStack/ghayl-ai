using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.RevokeScopeGrant;

public static class RevokeScopeGrantEndpoint
{
    internal static RouteHandlerBuilder MapRevokeScopeGrantEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/units/{id:guid}/grants/{recordId:guid}/revoke", async (Guid id, Guid recordId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RevokeScopeGrantCommand(id, recordId), ct).ConfigureAwait(false)))
            .WithName("RevokeScopeGrant").RequirePermission(OrganizationsPermissions.ManageGrants);
}
