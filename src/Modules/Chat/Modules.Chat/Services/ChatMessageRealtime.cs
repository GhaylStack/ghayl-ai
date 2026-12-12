using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Chat.Contracts.Authorization;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Identity.Contracts.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Chat.Services;

/// <summary>Signals current channel readers to fetch changes through the authorized HTTP API.</summary>
public sealed class ChatMessageRealtime(ChatDbContext db, ICurrentUser currentUser, IUserPermissionService permissions,
    IHubContext<AppHub> hub)
{
    public const string ChangedEvent = "ChatMessagesChanged";

    public async Task PublishAsync(Guid channelId, CancellationToken cancellationToken)
    {
        if (db.TenantInfo?.Id is not { Length: > 0 } tenant ||
            !string.Equals(tenant, currentUser.GetTenant(), StringComparison.Ordinal))
            return;

        // Read current membership after saving the change. A delayed notification carries no
        // channel, message, or attachment data if access changes before the backplane delivers it.
        var userIds = await db.Channels.AsNoTracking()
            .Where(c => c.Id == channelId && EF.Property<string>(c, "TenantId") == tenant)
            .SelectMany(c => c.Members.Select(member => member.UserId))
            .Distinct()
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);
        var groups = new List<string>(userIds.Length);
        foreach (var userId in userIds)
        {
            if (Guid.TryParse(userId, out var actor) && actor != Guid.Empty &&
                await permissions.HasPermissionAsync(userId, ChatPermissions.Channels.View, cancellationToken).ConfigureAwait(false))
                groups.Add(AppHub.TenantUserGroup(tenant, actor));
        }

        if (groups.Count > 0)
            await hub.Clients.Groups(groups).SendCoreAsync(ChangedEvent, [], cancellationToken).ConfigureAwait(false);
    }
}
