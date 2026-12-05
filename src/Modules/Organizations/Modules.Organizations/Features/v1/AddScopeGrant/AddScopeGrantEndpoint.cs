using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.AddScopeGrant;

public static class AddScopeGrantEndpoint
{
    internal static RouteHandlerBuilder MapAddScopeGrantEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/units/{id:guid}/grants", async (Guid id, AddScopeGrantCommand command, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(command with { Id = id }, ct).ConfigureAwait(false)))
            .WithName("AddScopeGrant").RequirePermission(OrganizationsPermissions.ManageGrants);
}
