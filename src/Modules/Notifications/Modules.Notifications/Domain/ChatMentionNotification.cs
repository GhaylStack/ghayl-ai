namespace GhaylAI.Modules.Notifications.Domain;

internal static class ChatMentionNotification
{
    internal const string Type = "chat.mention";
    internal const string Title = "You were mentioned in a conversation";
    internal const string Source = "Chat";

    private const string Prefix = "/chat/";
    private const string Separator = "?messageId=";
    private const int GuidLength = 36;
    private static readonly int MessageStart = Prefix.Length + GuidLength + Separator.Length;

    internal static string Link(Guid channelId, Guid messageId) => $"{Prefix}{channelId:D}{Separator}{messageId:D}";

    internal static bool TryReadLink(string? value, out Guid channelId, out Guid messageId)
    {
        channelId = Guid.Empty;
        messageId = Guid.Empty;
        return value is not null && value.Length == MessageStart + GuidLength &&
            value.StartsWith(Prefix, StringComparison.Ordinal) &&
            value.AsSpan(Prefix.Length + GuidLength, Separator.Length).SequenceEqual(Separator) &&
            Guid.TryParseExact(value.AsSpan(Prefix.Length, GuidLength), "D", out channelId) && channelId != Guid.Empty &&
            Guid.TryParseExact(value.AsSpan(MessageStart), "D", out messageId) && messageId != Guid.Empty;
    }
}
