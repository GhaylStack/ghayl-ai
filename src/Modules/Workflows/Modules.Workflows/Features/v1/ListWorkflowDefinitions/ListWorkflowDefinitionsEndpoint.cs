using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDefinitions;

public static class ListWorkflowDefinitionsEndpoint
{
    internal static RouteHandlerBuilder MapListWorkflowDefinitionsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/definitions", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListWorkflowDefinitionsQuery(), ct).ConfigureAwait(false)))
            .WithName("ListWorkflowDefinitions");
}
