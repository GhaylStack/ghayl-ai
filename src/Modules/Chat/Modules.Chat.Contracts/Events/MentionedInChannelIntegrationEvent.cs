using GhaylAI.Framework.Eventing.Abstractions;

namespace GhaylAI.Modules.Chat.Contracts.Events;

/// <summary>
/// One event per resolved <c>@user</c> mention inside a sent <see cref="MessageId"/>. Consumed by
/// the Notifications module to alert a current channel member. ChannelName and BodyPreview
/// are retained for compatibility with older producers and must be empty on new events.
/// </summary>
public sealed record MentionedInChannelIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    string? TenantId,
    string CorrelationId,
    string Source,
    Guid ChannelId,
    string? ChannelName,
    Guid MessageId,
    string AuthorUserId,
    string MentionedUserId,
    string BodyPreview) : IIntegrationEvent;
