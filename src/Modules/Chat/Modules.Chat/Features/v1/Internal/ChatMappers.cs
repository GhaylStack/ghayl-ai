using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Chat.Domain;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;

namespace GhaylAI.Modules.Chat.Features.v1.Internal;

internal static class ChatMappers
{
    public static ChannelMemberDto ToDto(this ChannelMember m) =>
        new(m.Id, m.UserId, m.Role, m.JoinedAtUtc, m.LastReadMessageId);

    public static ChannelDto ToDto(this ChatChannel c, int unreadCount = 0) =>
        new(
            c.Id,
            c.Type,
            c.Name,
            c.Slug,
            c.Description,
            c.IsPrivate,
            c.CreatedByUserId,
            c.CreatedAtUtc,
            c.UpdatedAtUtc,
            c.LastMessageAtUtc,
            unreadCount,
            c.Members.Select(m => m.ToDto()).ToList());

    public static MessageAttachmentDto ToDto(this MessageAttachment a)
    {
        // Realtime and send responses carry only an asset route. Delivery rechecks the reader.
        var assetId = a.FileAssetId.GetValueOrDefault();
        var url = assetId == Guid.Empty ? string.Empty
            : PresignedDownloadResponse.AuthenticatedContentUrl(assetId, inline: true).ToString();
        return new(a.Id, a.FileAssetId, url, a.ContentType, a.OriginalFileName, a.SizeBytes)
        {
            RequiresAuthorization = assetId != Guid.Empty,
        };
    }

    public static MessageReactionDto ToDto(this MessageReaction r) =>
        new(r.Id, r.MessageId, r.UserId, r.Emoji, r.CreatedAtUtc);

    public static MessageDto ToDto(this Message m) =>
        new(
            m.Id,
            m.ChannelId,
            m.AuthorUserId,
            m.Body,
            m.ParentMessageId,
            m.ReplyCount,
            m.EditedAtUtc,
            m.DeletedAtUtc,
            m.CreatedAtUtc,
            m.DeletedAtUtc is null ? m.Attachments.Select(a => a.ToDto()).ToList() : [],
            m.Reactions.Select(r => r.ToDto()).ToList(),
            m.IsPinned,
            m.PinnedByUserId,
            m.PinnedAtUtc);
}
