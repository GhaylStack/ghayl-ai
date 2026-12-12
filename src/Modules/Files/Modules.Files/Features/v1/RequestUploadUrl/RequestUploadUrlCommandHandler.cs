using System.Net;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Quota;
using GhaylAI.Framework.Shared.Quota;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Files.Contracts.v1.Commands;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Localization;
using GhaylAI.Modules.Files.Services;
using Mediator;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Files.Features.v1.RequestUploadUrl;

public sealed class RequestUploadUrlCommandHandler(
    FilesDbContext db,
    IStorageService storage,
    FileAccessPolicyRegistry policies,
    IQuotaService quotas,
    ICurrentUser currentUser,
    IOptions<FilesOptions> options)
    : ICommandHandler<RequestUploadUrlCommand, PresignedUploadResponse>
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public async ValueTask<PresignedUploadResponse> Handle(RequestUploadUrlCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);

        var tenantId = currentUser.GetTenant() ?? throw new UnauthorizedException("invalid tenant")
            .Localized("Error.InvalidTenant");
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty)
        {
            throw new UnauthorizedException("no current user").Localized("Error.NoCurrentUser");
        }

        // Category lookup + extension/size validation.
        if (!options.Value.Categories.TryGetValue(cmd.Category, out var category))
        {
            throw new CustomException($"Unknown category '{cmd.Category}'.", (IEnumerable<string>?)null, HttpStatusCode.BadRequest)
                .Localized<FilesResources>("Files.UnknownCategory", cmd.Category);
        }

        var extension = Path.GetExtension(cmd.FileName);
        if (string.IsNullOrWhiteSpace(extension) ||
            !category.AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new CustomException(
                $"Extension '{extension}' not allowed for category '{cmd.Category}'.",
                (IEnumerable<string>?)null,
                HttpStatusCode.BadRequest)
                .Localized<FilesResources>("Files.ExtensionNotAllowed", extension, cmd.Category);
        }

        if (cmd.SizeBytes > category.MaxBytes)
        {
            throw new CustomException(
                $"File exceeds max size of {category.MaxBytes} bytes for category '{cmd.Category}'.",
                (IEnumerable<string>?)null,
                HttpStatusCode.BadRequest)
                .Localized<FilesResources>("Files.FileExceedsMaxSize", category.MaxBytes, cmd.Category);
        }

        // Authorization: policy must exist and allow the attach.
        var policy = policies.Resolve(cmd.OwnerType)
            ?? throw new ForbiddenException($"No file access policy registered for owner type '{cmd.OwnerType}'.")
                .Localized<FilesResources>("Files.NoPolicyForOwnerType", cmd.OwnerType);
        if ((policy.RequiresPrivateFiles && cmd.Visibility != Visibility.Private) ||
            !await policy.CanAttachAsync(cmd.OwnerId, userId.ToString(), cancellationToken).ConfigureAwait(false))
        {
            throw new ForbiddenException("Not allowed to attach files to this owner.")
                .Localized<FilesResources>("Files.NotAllowedToAttach");
        }

        // Quota pre-check (no debit yet — debit happens on finalize with actual bytes).
        var quotaCheck = await quotas.CheckAsync(tenantId, QuotaResource.StorageBytes, cmd.SizeBytes, cancellationToken).ConfigureAwait(false);
        if (!quotaCheck.Allowed)
        {
            throw new CustomException(
                $"Storage quota exceeded ({quotaCheck.CurrentUsage}/{quotaCheck.Limit} bytes).",
                (IEnumerable<string>?)null,
                (HttpStatusCode)507)
                .Localized<FilesResources>("Files.StorageQuotaExceeded", quotaCheck.CurrentUsage, quotaCheck.Limit);
        }

        // Generate id + storage key + presigned URL.
        var id = Guid.CreateVersion7();
        var storageKey = StorageKeyBuilder.Build(tenantId, cmd.OwnerType, id, cmd.FileName, DateTimeOffset.UtcNow, cmd.Visibility);
        if (storage.UsesLocalUpload && cmd.Visibility == Visibility.Public)
            storageKey = StorageKeyBuilder.StageLocalPublic(storageKey);
        var ttl = TimeSpan.FromMinutes(options.Value.UploadUrlTtlMinutes);
        // The presigned PUT is signed for this Content-Type and the object is served with it, so it comes
        // from the validated extension, never from the client: "photo.png" declared as text/html would
        // otherwise be stored, and later served, as HTML (stored XSS). The browser sends the
        // RequiredHeaders it gets back, so it always matches the signature.
        var contentType = ContentTypes.TryGetContentType(storageKey, out var mapped) ? mapped : "application/octet-stream";
        var presigned = await storage.GenerateUploadUrlAsync(storageKey, contentType, category.MaxBytes, ttl, cancellationToken).ConfigureAwait(false);

        var asset = FileAsset.CreatePending(
            id: id,
            ownerType: policy.RequiresPrivateFiles ? policy.OwnerType : cmd.OwnerType,
            ownerId: cmd.OwnerId,
            originalFileName: cmd.FileName,
            sanitizedFileName: StorageKeyBuilder.Sanitize(cmd.FileName),
            contentType: contentType,
            declaredSizeBytes: cmd.SizeBytes,
            storageKey: storageKey,
            visibility: cmd.Visibility,
            createdByUserId: userId.ToString(),
            uploadDeadline: DateTimeOffset.UtcNow.Add(ttl));

        db.FileAssets.Add(asset);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (!string.Equals(presigned.Url.Scheme, "local", StringComparison.Ordinal))
            return new PresignedUploadResponse(asset.Id, presigned.Url, presigned.RequiredHeaders, presigned.ExpiresAt);

        var headers = new Dictionary<string, string>(presigned.RequiredHeaders, StringComparer.OrdinalIgnoreCase)
        {
            // The upload reservation is a request precondition, not a query parameter.
            ["If-Match"] = $"\"{presigned.Url.AbsolutePath.TrimStart('/')}\"",
        };
        var uploadPath = new Uri($"/api/v1/files/{asset.Id:D}/upload-content", UriKind.Relative);
        return new PresignedUploadResponse(asset.Id, uploadPath, headers, presigned.ExpiresAt) { RequiresAuthorization = true };
    }
}
