using GhaylAI.Framework.Web.Idempotency;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Workflows.Contracts;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.RevokeWorkflowDelegation;

public static class DeleteWorkflowDelegationEndpoint
{
    internal static RouteHandlerBuilder MapDeleteWorkflowDelegationEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/delegations/revoke", async (RevokeWorkflowDelegationCommand command, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(command, ct).ConfigureAwait(false)))
            .WithName("DeleteWorkflowDelegation").RequirePermission(WorkflowPermissions.Delegate)
            .WithIdempotency();
}
