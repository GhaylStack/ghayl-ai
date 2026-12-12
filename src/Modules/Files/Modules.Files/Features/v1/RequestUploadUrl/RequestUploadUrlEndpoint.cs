using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Web.Idempotency;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Files.Contracts.Authorization;
using GhaylAI.Modules.Files.Contracts.v1.Commands;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Files.Features.v1.RequestUploadUrl;

public static class RequestUploadUrlEndpoint
{
    internal static RouteHandlerBuilder MapRequestUploadUrlEndpoint(this IEndpointRouteBuilder endpoints)
    {
        // The response is a presigned URL, so the replay window is the URL's own lifetime. Read at
        // map time from the same option the handler mints it with, so the two cannot drift.
        var uploadUrlTtl = TimeSpan.FromMinutes(
            endpoints.ServiceProvider.GetRequiredService<IOptions<FilesOptions>>().Value.UploadUrlTtlMinutes);

        return endpoints.MapPost("/upload-url",
                async (RequestUploadUrlCommand command, IMediator mediator, CancellationToken ct) =>
                    Results.Ok(await mediator.Send(command, ct)))
            .WithName("RequestFileUploadUrl")
            .WithSummary("Reserve an authenticated local or presigned object-store upload")
            .NoAuditBody()
            .RequirePermission(FilesPermissions.Upload)
            .WithIdempotency(uploadUrlTtl);
    }
}
