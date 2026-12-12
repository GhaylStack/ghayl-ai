using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.GetWorkflowRequest;

public static class GetWorkflowRequestEndpoint
{
    internal static RouteHandlerBuilder MapGetWorkflowRequestEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/requests/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetWorkflowRequestQuery(id), ct).ConfigureAwait(false)))
            .WithName("GetWorkflowRequest");
}
