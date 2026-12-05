using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDelegations;

public static class ListWorkflowDelegationsEndpoint
{
    internal static RouteHandlerBuilder MapListWorkflowDelegationsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/delegations", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListWorkflowDelegationsQuery(), ct).ConfigureAwait(false)))
            .WithName("ListWorkflowDelegations");
}
