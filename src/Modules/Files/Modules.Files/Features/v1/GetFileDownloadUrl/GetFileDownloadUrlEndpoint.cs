using GhaylAI.Modules.Files.Contracts.v1.Queries;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Files.Features.v1.GetFileDownloadUrl;

public static class GetFileDownloadUrlEndpoint
{
    internal static RouteHandlerBuilder MapGetFileDownloadUrlEndpoint(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/{id:guid}/url",
                async (Guid id, bool? inline, IMediator mediator, CancellationToken cancellationToken) =>
                    Results.Ok(await mediator.Send(new GetFileDownloadUrlQuery(id, inline ?? false), cancellationToken)))
            .WithName("GetFileDownloadUrl")
            .WithSummary("Resolve a file download path")
            .WithDescription("Private files require an authenticated request to the returned API path. Public files may use a storage URL. Pass ?inline=true to request a supported inline preview.")
            .RequireAuthorization();
}
