using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Contracts.v1.Queries;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Features.v1.Internal;
using GhaylAI.Modules.Files.Services;
using Mediator;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Files.Features.v1.GetFileDownloadUrl;

public sealed class GetFileDownloadUrlQueryHandler(
    FilesDbContext db,
    IStorageService storage,
    FileAccessPolicyRegistry policies,
    ICurrentUser currentUser,
    IOptions<FilesOptions> options)
    : IQueryHandler<GetFileDownloadUrlQuery, PresignedDownloadResponse>
{
    public async ValueTask<PresignedDownloadResponse> Handle(GetFileDownloadUrlQuery q, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(q);

        var asset = await FileReadAccess.RequireAvailableAsync(db, policies, currentUser, q.FileAssetId, cancellationToken)
            .ConfigureAwait(false);
        if (!FileAssetMapper.HasPublishedAddress(asset))
        {
            return new(PresignedDownloadResponse.AuthenticatedContentUrl(asset.Id, q.Inline), null)
            {
                RequiresAuthorization = true,
            };
        }

        var ttl = TimeSpan.FromMinutes(options.Value.DownloadUrlTtlMinutes);
        var url = await storage.GenerateDownloadUrlAsync(asset.StorageKey, ttl, FileReadAccess.Disposition(asset, q.Inline).ToString(),
            cancellationToken).ConfigureAwait(false);
        return new PresignedDownloadResponse(url, DateTimeOffset.UtcNow.Add(ttl));
    }
}
