using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Files.Features.v1.GetFileDownloadUrl;

internal static class GetFileContentEndpoint
{
    // An inline preview must not run active content in the browser's origin.
    private static readonly HashSet<string> InlineTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif", "application/pdf", "text/plain", "text/csv",
    };

    internal static RouteHandlerBuilder MapGetFileContentEndpoint(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/{id:guid}/content", DownloadAsync)
            .WithName("GetFileContent")
            .WithSummary("Read a file using the current tenant and file access policy")
            .RequireAuthorization()
            .NoAuditBody();

    private static async Task<IResult> DownloadAsync(Guid id, bool? inline, HttpContext context, FilesDbContext db,
        FileAccessPolicyRegistry policies, ICurrentUser currentUser, IStorageService storage, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var asset = await FileReadAccess.RequireAvailableAsync(db, policies, currentUser, id, cancellationToken)
            .ConfigureAwait(false);
        var content = await storage.DownloadAsync(asset.StorageKey, cancellationToken).ConfigureAwait(false)
            ?? throw FileReadAccess.Missing();

        var inlineType = inline == true && InlineTypes.Contains(asset.ContentType) ? asset.ContentType : null;
        context.Response.Headers.ContentDisposition = FileReadAccess.Disposition(asset, inlineType is not null).ToString();
        context.Response.Headers["Content-Security-Policy"] = "sandbox";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.Stream(content.Stream, inlineType ?? "application/octet-stream", enableRangeProcessing: content.Stream.CanSeek);
    }
}
