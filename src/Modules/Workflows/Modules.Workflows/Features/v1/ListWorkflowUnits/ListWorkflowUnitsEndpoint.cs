using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.ListWorkflowUnits;

public static class ListWorkflowUnitsEndpoint
{
    internal static RouteHandlerBuilder MapListWorkflowUnitsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/units", async (string permission, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListWorkflowUnitsQuery(permission), ct).ConfigureAwait(false)))
            .WithName("ListWorkflowUnits");
}
