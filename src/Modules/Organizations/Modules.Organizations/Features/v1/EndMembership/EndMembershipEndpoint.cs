using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Organizations.Features.v1.EndMembership;

public static class EndMembershipEndpoint
{
    internal static RouteHandlerBuilder MapEndMembershipEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/units/{id:guid}/memberships/{recordId:guid}/end", async (Guid id, Guid recordId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new EndMembershipCommand(id, recordId), ct).ConfigureAwait(false)))
            .WithName("EndMembership").RequirePermission(OrganizationsPermissions.ManageMembers);
}
