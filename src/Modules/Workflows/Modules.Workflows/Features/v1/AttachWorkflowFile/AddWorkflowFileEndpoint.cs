using GhaylAI.Framework.Web.Idempotency;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Workflows.Contracts;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Workflows.Features.v1.AttachWorkflowFile;

public static class AddWorkflowFileEndpoint
{
    internal static RouteHandlerBuilder MapAddWorkflowFileEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/requests/attachments", async (AttachWorkflowFileCommand command, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(command, ct).ConfigureAwait(false)))
            .WithName("AddWorkflowFile").RequirePermission(WorkflowPermissions.Request)
            .WithIdempotency();
}
