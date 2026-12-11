using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Chat.Contracts.Authorization;
using GhaylAI.Modules.Chat.Contracts.v1.Commands;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Chat.Localization;
using GhaylAI.Modules.Chat.Services;
using GhaylAI.Modules.Identity.Contracts.Services;
using Mediator;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Chat.Features.v1.Messages.DeleteMessage;

public sealed class DeleteMessageCommandHandler(
    ChatDbContext db,
    ICurrentUser currentUser,
    IUserPermissionService permissions,
    IHubContext<AppHub> hub)
    : ICommandHandler<DeleteMessageCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteMessageCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty) throw new UnauthorizedException("no current user").Localized("Error.NoCurrentUser");
        var currentUserId = userId.ToString();

        var channelId = await db.Messages.Where(m => m.Id == cmd.MessageId)
            .Select(m => (Guid?)m.ChannelId).SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("Message not found.").Localized<ChatResources>("Chat.MessageNotFound");

        bool isModerator = await permissions
            .HasPermissionAsync(currentUserId, ChatPermissions.Messages.DeleteAny, cancellationToken)
            .ConfigureAwait(false);

        await ChatMessageWriteTransaction.PersistAsync(db, channelId, currentUserId, async ct =>
        {
            // Removing the last live link revokes file eligibility for a subsequent send.
            // Resolve the message under the same channel lock used to attach those files.
            var message = await db.Messages.SingleAsync(m => m.Id == cmd.MessageId && m.ChannelId == channelId, ct)
                .ConfigureAwait(false);
            if (message.DeletedAtUtc.HasValue) return;
            message.SoftDelete(currentUserId, isModerator);
            if (message.ParentMessageId is { } parentId)
            {
                var parent = await db.Messages.FirstOrDefaultAsync(m => m.Id == parentId, ct).ConfigureAwait(false);
                parent?.DecrementReplyCount();
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        await hub.Clients.Group($"channel:{channelId}")
            .SendAsync("ChatMessageDeleted", new { channelId, messageId = cmd.MessageId }, cancellationToken)
            .ConfigureAwait(false);
        return Unit.Value;
    }
}
