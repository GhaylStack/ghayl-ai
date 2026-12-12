using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace GhaylAI.Modules.Files.Services;

internal static class FileReadAccess
{
    internal static async Task<FileAsset> RequireAvailableAsync(FilesDbContext db, FileAccessPolicyRegistry policies,
        ICurrentUser currentUser, Guid assetId, CancellationToken cancellationToken)
    {
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty) throw Missing();
        var asset = await db.FileAssets.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == assetId && x.Status == FileAssetStatus.Available, cancellationToken)
            .ConfigureAwait(false) ?? throw Missing();
        var policy = policies.Resolve(asset.OwnerType) ?? throw Missing();
        var context = new FileAccessContext(asset.Id, asset.OwnerType, asset.OwnerId, asset.CreatedByUserId, (int)asset.Visibility);
        if (!await policy.CanReadAsync(context, userId.ToString(), cancellationToken).ConfigureAwait(false))
            throw Missing();
        return asset;
    }

    internal static CustomException Missing()
        => new NotFoundException("file not found").Localized<FilesResources>("Files.FileNotFound");

    internal static ContentDispositionHeaderValue Disposition(FileAsset asset, bool inline)
        => new(inline ? "inline" : "attachment")
        {
            FileName = HeaderUtilities.EscapeAsQuotedString(asset.FileName),
            FileNameStar = asset.OriginalFileName,
        };
}
