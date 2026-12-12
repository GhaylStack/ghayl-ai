using System.Diagnostics;
using System.Net;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Quota;
using GhaylAI.Framework.Shared.Quota;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Files.Contracts.Events;
using GhaylAI.Modules.Files.Contracts.v1.Commands;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Features.v1.Internal;
using GhaylAI.Modules.Files.Localization;
using GhaylAI.Modules.Files.Services;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GhaylAI.Modules.Files.Features.v1.FinalizeUpload;

public sealed partial class FinalizeUploadCommandHandler(
    FilesDbContext db,
    IStorageService storage,
    IFileScanner scanner,
    IQuotaService quotas,
    IOutboxWriter outbox,
    ICurrentUser currentUser,
    FileStorageRelocator relocator,
    ILogger<FinalizeUploadCommandHandler> logger,
    FileAccessPolicyRegistry? policies = null)
    : ICommandHandler<FinalizeUploadCommand, FileAssetDto>
{
    public async ValueTask<FileAssetDto> Handle(FinalizeUploadCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        var tenantId = currentUser.GetTenant() ?? throw new UnauthorizedException("invalid tenant")
            .Localized("Error.InvalidTenant");
        var userId = currentUser.GetUserId().ToString();

        var asset = await db.FileAssets
            .FirstOrDefaultAsync(f => f.Id == cmd.FileAssetId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("file not found").Localized<FilesResources>("Files.FileNotFound");

        if (!string.Equals(asset.CreatedByUserId, userId, StringComparison.Ordinal))
        {
            throw new ForbiddenException("not your pending file").Localized<FilesResources>("Files.NotYourPendingFile");
        }
        await RequireCurrentAttachAsync(asset, userId, cancellationToken).ConfigureAwait(false);
        if (asset.Status == FileAssetStatus.Available && asset.Visibility == Visibility.Public &&
            storage.UsesLocalUpload && asset.StorageKey.StartsWith(StorageKeyBuilder.LocalPendingPublicRoot, StringComparison.Ordinal))
        {
            var published = await TryMoveUnderVisibilityRootAsync(asset, cancellationToken).ConfigureAwait(false);
            return FileAssetMapper.ToDto(published, FileAssetMapper.PublishedUrl(published, storage));
        }
        if (asset.Status != FileAssetStatus.PendingUpload)
        {
            throw new CustomException("file already finalized", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
                .Localized<FilesResources>("Files.AlreadyFinalized");
        }

        var head = await storage.HeadObjectAsync(asset.StorageKey, cancellationToken).ConfigureAwait(false)
            ?? throw new CustomException("upload not received", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
                .Localized<FilesResources>("Files.UploadNotReceived");

        // Allow declared+1% slack (S3 may differ slightly on multipart). Reject larger sizes.
        var maxAllowed = asset.SizeBytes + Math.Max(1024L, asset.SizeBytes / 100);
        if (head.SizeBytes > maxAllowed)
        {
            await storage.RemoveAsync(asset.StorageKey, cancellationToken).ConfigureAwait(false);
            db.FileAssets.Remove(asset);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            throw new CustomException(
                $"uploaded size ({head.SizeBytes}) exceeds declared ({asset.SizeBytes})",
                (IEnumerable<string>?)null,
                HttpStatusCode.BadRequest)
                .Localized<FilesResources>("Files.UploadedSizeExceedsDeclared", head.SizeBytes, asset.SizeBytes);
        }

        if (!string.Equals(head.ContentType, asset.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            await storage.RemoveAsync(asset.StorageKey, cancellationToken).ConfigureAwait(false);
            db.FileAssets.Remove(asset);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            throw new CustomException(
                "uploaded content-type mismatch",
                (IEnumerable<string>?)null,
                HttpStatusCode.BadRequest)
                .Localized<FilesResources>("Files.ContentTypeMismatch");
        }

        var scanResult = await scanner.ScanAsync(asset.StorageKey, cancellationToken).ConfigureAwait(false);
        if (storage.UsesLocalUpload)
            await RequireCurrentAttachAsync(asset, userId, cancellationToken).ConfigureAwait(false);
        asset.MarkAvailable(head.SizeBytes, scanResult);

        // Debit quota with the actual bytes. Refunded on hard purge by PurgeDeletedFilesJob.
        await quotas.RecordAsync(tenantId, QuotaResource.StorageBytes, head.SizeBytes, cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var correlationId = Activity.Current?.Id ?? Guid.NewGuid().ToString();

        // Outbox rather than the bus: a crash between the SaveChanges above and delivery would
        // otherwise leave the file marked available with no consumer ever told about it.
        await outbox.AddAsync(new FileFinalizedIntegrationEvent(
            Id: Guid.NewGuid(),
            OccurredOnUtc: DateTime.UtcNow,
            TenantId: tenantId,
            CorrelationId: correlationId,
            Source: "Files",
            FileAssetId: asset.Id,
            OwnerType: asset.OwnerType,
            OwnerId: asset.OwnerId,
            ContentType: asset.ContentType,
            SizeBytes: asset.SizeBytes,
            FinalStatus: (int)asset.Status), cancellationToken).ConfigureAwait(false);

        // Local public uploads start in private staging. Publish only after the file is Available.
        // This also handles older pending uploads whose storage key lacks a visibility root.
        if (asset.Status == FileAssetStatus.Available
            && !StorageKeyBuilder.IsUnderVisibilityRoot(asset.StorageKey, asset.Visibility))
        {
            asset = await TryMoveUnderVisibilityRootAsync(asset, cancellationToken).ConfigureAwait(false);
        }

        return FileAssetMapper.ToDto(asset, storage.UsesLocalUpload ? FileAssetMapper.PublishedUrl(asset, storage) : null);
    }

    private IFileAccessPolicy? RequirePublicationPolicy(FileAsset asset)
    {
        var policy = string.IsNullOrWhiteSpace(asset.OwnerType) ? null : policies?.Resolve(asset.OwnerType);
        if (asset.Visibility == Visibility.Public && policy is not { RequiresPrivateFiles: false })
            throw new ForbiddenException();
        return policy;
    }

    private async Task RequireCurrentAttachAsync(FileAsset asset, string userId, CancellationToken ct)
    {
        var policy = RequirePublicationPolicy(asset);
        if ((storage.UsesLocalUpload || policy?.RequiresPrivateFiles is true) &&
            (policy is null || (policy.RequiresPrivateFiles && asset.Visibility != Visibility.Private) ||
             !await policy.CanAttachAsync(asset.OwnerId, userId, ct).ConfigureAwait(false)))
            throw new ForbiddenException();
    }

    // Best-effort: the finalize above is already committed, so a failed move must not turn into an error
    // for a file that is Available. A local public file stays private until finalization is retried.
    // The existing migration can still retry publication of public files with legacy unrooted keys.
    private async Task<FileAsset> TryMoveUnderVisibilityRootAsync(FileAsset asset, CancellationToken cancellationToken)
    {
        try
        {
            return await relocator.ApplyAsync(
                asset.Id,
                current =>
                {
                    // Check the row locked for this copy, including on a retried local publication.
                    _ = RequirePublicationPolicy(current);
                    return current.Status == FileAssetStatus.Available
                        && !StorageKeyBuilder.IsUnderVisibilityRoot(current.StorageKey, current.Visibility);
                },
                cancellationToken).ConfigureAwait(false) ?? asset;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ForbiddenException))
        {
            LogMoveDeferred(logger, ex, asset.Id, asset.StorageKey);
            return asset;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "[Files] finalized file {FileAssetId} but deferred the move from storage key {StorageKey}")]
    private static partial void LogMoveDeferred(ILogger logger, Exception exception, Guid fileAssetId, string storageKey);
}
