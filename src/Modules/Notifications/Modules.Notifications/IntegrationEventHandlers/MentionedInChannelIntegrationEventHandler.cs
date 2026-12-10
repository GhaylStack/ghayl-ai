using GhaylAI.Modules.Identity.Contracts.Services;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Chat.Contracts.Events;
using GhaylAI.Modules.Notifications.Data;
using GhaylAI.Modules.Notifications.Domain;
using GhaylAI.Modules.Notifications.Features.v1.Internal;
using Microsoft.AspNetCore.SignalR;

namespace GhaylAI.Modules.Notifications.IntegrationEventHandlers;

/// <summary>
/// Subscribes to <see cref="MentionedInChannelIntegrationEvent"/> emitted by the Chat module's
/// <c>SendMessageCommandHandler</c>. Writes a row to the recipient's inbox and pushes a
/// <c>NotificationCreated</c> event to the mentioned user's SignalR group so the bell badge
/// updates live.
///
/// The handler runs in the same scope as the Chat publish (in-memory bus, synchronous dispatch),
/// so any exception will surface to the request — we keep the work minimal to avoid making
/// SendMessage slow.
/// </summary>
public sealed class MentionedInChannelIntegrationEventHandler(
    NotificationsDbContext db,
    IHubContext<AppHub> hub,
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor,
    IChannelMembershipChecker membership, IMobileNotificationDelivery? push = null)
    : IIntegrationEventHandler<MentionedInChannelIntegrationEvent>
{
    public async Task HandleAsync(MentionedInChannelIntegrationEvent @event, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(@event);

        // Fail loud on a tenant mismatch rather than write to the wrong tenant: the DbContext captures its
        // tenant at construction, so a future publisher omitting the context would leak cross-tenant silently.
        var ambientTenantId = tenantAccessor.MultiTenantContext.TenantInfo?.Id;
        if (string.IsNullOrEmpty(ambientTenantId) ||
            !string.Equals(ambientTenantId, @event.TenantId, StringComparison.Ordinal) ||
            !string.Equals(ambientTenantId, db.TenantInfo?.Id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Tenant context mismatch handling {nameof(MentionedInChannelIntegrationEvent)}. The publisher must " +
                "establish the tenant's Finbuckle context before publishing (see eventing rules).");
        }

        if (@event.ChannelId == Guid.Empty || @event.MessageId == Guid.Empty ||
            !Guid.TryParseExact(@event.MentionedUserId, "D", out var recipient) || recipient == Guid.Empty)
            return;

        string recipientId = recipient.ToString("D");
        if (!await membership.IsMemberAsync(@event.ChannelId, recipientId, ct).ConfigureAwait(false))
            return;

        var notification = Notification.Create(
            userId: recipientId,
            type: ChatMentionNotification.Type,
            title: ChatMentionNotification.Title,
            body: null,
            link: ChatMentionNotification.Link(@event.ChannelId, @event.MessageId),
            source: ChatMentionNotification.Source,
            metadata: null);

        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        // Membership may change before a realtime message reaches the browser.
        // Only the current inbox read may expose the stored navigation target.
        await hub.Clients.Group(AppHub.TenantUserGroup(ambientTenantId, recipient))
            .SendAsync("NotificationCreated", notification.ToDto(), ct)
            .ConfigureAwait(false);

        if (push is not null) await push.NotifyAsync(ambientTenantId, notification.UserId, ct).ConfigureAwait(false);
    }
}
