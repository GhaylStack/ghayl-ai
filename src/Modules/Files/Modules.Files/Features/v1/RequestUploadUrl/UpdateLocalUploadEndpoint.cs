using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Storage.Local;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Files.Contracts.Authorization;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GhaylAI.Modules.Files.Features.v1.RequestUploadUrl;

internal static class UpdateLocalUploadEndpoint
{
    internal static RouteHandlerBuilder MapPutLocalUploadEndpoint(this IEndpointRouteBuilder endpoints)
        => endpoints.MapPut("/{id:guid}/upload-content", PutAsync)
            .WithName("PutLocalFileUpload")
            .WithSummary("Write a pending local file with the current upload permission")
            .RequirePermission(FilesPermissions.Upload)
            .NoAuditBody();

    private static async Task<IResult> PutAsync(Guid id, HttpContext context, FilesDbContext db,
        ICurrentUser currentUser, FileAccessPolicyRegistry policies, IStorageService storage, CancellationToken ct)
    {
        if (!storage.UsesLocalUpload) return Results.NotFound();
        var local = context.RequestServices.GetService<LocalStorageService>();
        if (local is null) return Results.NotFound();

        var asset = await RequirePendingAsync(db, currentUser, policies, id, ct).ConfigureAwait(false);
        if (context.Request.ContentLength is { } length && length != asset.SizeBytes)
            return Results.BadRequest();
        if (!string.Equals(context.Request.ContentType, asset.ContentType, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        var match = context.Request.Headers.IfMatch.ToString();
        if (match.Length != 34 || match[0] != '"' || match[^1] != '"' ||
            !Guid.TryParseExact(match.AsSpan(1, 32), "N", out _))
            return Results.StatusCode(StatusCodes.Status412PreconditionFailed);
        var token = LocalStorageService.SharedTokenStore.Consume(match[1..^1], asset.StorageKey);
        if (token is null || asset.SizeBytes <= 0 || asset.SizeBytes > token.MaxBytes ||
            !string.Equals(token.ContentType, asset.ContentType, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status412PreconditionFailed);

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = asset.SizeBytes;

        var stored = await local.StorePendingUploadAsync(asset.StorageKey, context.Request.Body, asset.SizeBytes,
            async cancellationToken =>
            {
                var current = await RequirePendingAsync(db, currentUser, policies, id, cancellationToken).ConfigureAwait(false);
                if (DateTimeOffset.UtcNow >= token.ExpiresAt ||
                    !string.Equals(current.StorageKey, asset.StorageKey, StringComparison.Ordinal))
                    throw FileReadAccess.Missing();
            }, ct).ConfigureAwait(false);
        return stored ? Results.NoContent() : Results.BadRequest();
    }

    private static async Task<FileAsset> RequirePendingAsync(FilesDbContext db, ICurrentUser currentUser,
        FileAccessPolicyRegistry policies, Guid id, CancellationToken ct)
    {
        var actor = currentUser.GetUserId();
        var tenant = currentUser.GetTenant();
        if (actor == Guid.Empty || string.IsNullOrWhiteSpace(tenant) ||
            !string.Equals(db.TenantInfo?.Id, tenant, StringComparison.Ordinal))
            throw FileReadAccess.Missing();

        var owner = actor.ToString();
        var asset = await db.FileAssets.AsNoTracking().SingleOrDefaultAsync(file =>
            file.Id == id && file.CreatedByUserId == owner && file.Status == FileAssetStatus.PendingUpload, ct)
            .ConfigureAwait(false) ?? throw FileReadAccess.Missing();
        var policy = policies.Resolve(asset.OwnerType) ?? throw FileReadAccess.Missing();
        if (asset.UploadDeadline is not { } deadline || deadline <= DateTimeOffset.UtcNow ||
            (policy.RequiresPrivateFiles && asset.Visibility != Visibility.Private) ||
            !await policy.CanAttachAsync(asset.OwnerId, owner, ct).ConfigureAwait(false))
            throw FileReadAccess.Missing();
        return asset;
    }
}
