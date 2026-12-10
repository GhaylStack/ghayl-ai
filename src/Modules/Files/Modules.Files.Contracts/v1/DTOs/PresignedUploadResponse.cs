namespace GhaylAI.Modules.Files.Contracts.v1.DTOs;

public sealed record PresignedUploadResponse(
    Guid FileAssetId,
    Uri UploadUrl,
    IReadOnlyDictionary<string, string> RequiredHeaders,
    DateTimeOffset ExpiresAt)
{
    public bool RequiresAuthorization { get; init; }
}
