using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Services;

namespace GhaylAI.Modules.Files.Features.v1.Internal;

/// <summary>
/// Shared mapper from FileAsset → FileAssetDto so handlers don't duplicate the projection.
/// </summary>
internal static class FileAssetMapper
{
    public static bool HasPublishedAddress(FileAsset file) =>
        file.Visibility == Visibility.Public && file.Status == FileAssetStatus.Available &&
        !StorageKeyBuilder.IsUnderVisibilityRoot(file.StorageKey, Visibility.Private);

    public static string? PublishedUrl(FileAsset file, IStorageService storage) =>
        HasPublishedAddress(file) ? storage.BuildPublicUrl(file.StorageKey) : null;

    public static FileAssetDto ToDto(FileAsset f, string? publicUrl = null) =>
        new(f.Id, f.OwnerType, f.OwnerId, f.OriginalFileName, f.ContentType, f.SizeBytes,
            f.Visibility, f.Status, (int)f.ScanStatus, f.CreatedAtUtc, publicUrl,
            f.CreatedByUserId, f.DeletedOnUtc, f.DeletedBy);
}
