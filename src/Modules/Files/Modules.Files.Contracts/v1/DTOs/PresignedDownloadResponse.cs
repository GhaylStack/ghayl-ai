namespace GhaylAI.Modules.Files.Contracts.v1.DTOs;

public sealed record PresignedDownloadResponse(Uri Url, DateTimeOffset? ExpiresAt)
{
    public bool RequiresAuthorization { get; init; }

    public static Uri AuthenticatedContentUrl(Guid fileAssetId, bool inline) =>
        new($"/api/v1/files/{fileAssetId:D}/content{(inline ? "?inline=true" : string.Empty)}", UriKind.Relative);
}
