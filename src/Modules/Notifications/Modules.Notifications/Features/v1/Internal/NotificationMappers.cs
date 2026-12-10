using GhaylAI.Modules.Notifications.Contracts.v1.DTOs;
using GhaylAI.Modules.Notifications.Domain;

namespace GhaylAI.Modules.Notifications.Features.v1.Internal;

internal static class NotificationMappers
{
    public static NotificationDto ToDto(this Notification n, IReadOnlySet<Guid>? channelIds = null)
    {
        if (n.Type != ChatMentionNotification.Type)
            return new(n.Id, n.Type, n.Title, n.Body, n.Link, n.Source, n.MetadataJson, n.ReadAtUtc, n.CreatedAtUtc);

        string? link = null;
        if (channelIds is not null &&
            ChatMentionNotification.TryReadLink(n.Link, out var channelId, out var messageId) &&
            channelIds.Contains(channelId))
            link = ChatMentionNotification.Link(channelId, messageId);

        return new(n.Id, n.Type, ChatMentionNotification.Title, null, link, ChatMentionNotification.Source, "{}", n.ReadAtUtc, n.CreatedAtUtc);
    }
}
