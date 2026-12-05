using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.ListMyWorkflowRequests;

public static class ListMyWorkflowRequestsEndpoint
{
    internal static RouteHandlerBuilder MapListMyWorkflowRequestsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/requests", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListMyWorkflowRequestsQuery(), ct).ConfigureAwait(false)))
            .WithName("ListMyWorkflowRequests");
}
