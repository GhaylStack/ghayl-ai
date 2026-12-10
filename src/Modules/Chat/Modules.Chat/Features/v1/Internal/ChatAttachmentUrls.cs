using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Contracts.v1.Queries;
using Mediator;

namespace GhaylAI.Modules.Chat.Features.v1.Internal;

/// <summary>Resolves current attachment access for history, without returning stored links.</summary>
internal static class ChatAttachmentUrls
{
    public static async Task<List<MessageDto>> ResolveAsync(
        IReadOnlyList<MessageDto> messages,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(mediator);

        var ids = messages.SelectMany(m => m.Attachments)
            .Select(a => a.FileAssetId.GetValueOrDefault())
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        var resolved = new Dictionary<Guid, PresignedDownloadResponse>(ids.Count);

        // Each lookup uses the same scoped Files DbContext.
        foreach (var id in ids)
        {
            try
            {
                resolved[id] = await mediator.Send(new GetFileDownloadUrlQuery(id, Inline: true), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A stale or unresolved attachment must not fall back to a stored URL.
            }
        }

        return [.. messages.Select(m => m with
        {
            Attachments = [.. m.Attachments.Select(a =>
                a.FileAssetId is { } id && resolved.TryGetValue(id, out var file)
                    ? a with { Url = file.Url.ToString(), RequiresAuthorization = file.RequiresAuthorization }
                    : a with { Url = string.Empty, RequiresAuthorization = false })],
        })];
    }
}
