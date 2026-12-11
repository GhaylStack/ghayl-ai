using System.Diagnostics;
using System.Net;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Modules.Chat.Authorization;
using GhaylAI.Modules.Chat.Contracts.Events;
using GhaylAI.Modules.Chat.Contracts.v1.Commands;
using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Chat.Domain;
using GhaylAI.Modules.Chat.Features.v1.Internal;
using GhaylAI.Modules.Chat.Localization;
using GhaylAI.Modules.Chat.Services;
using GhaylAI.Modules.Files.Contracts;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Chat.Features.v1.Messages.SendMessage;

public sealed class SendMessageCommandHandler(
    ChatDbContext db,
    ICurrentUser currentUser,
    ChatMessageRealtime realtime,
    IMentionResolver mentionResolver,
    IEventBus eventBus,
    IPrivateFileReferenceReader files)
    : ICommandHandler<SendMessageCommand, MessageDto>
{
    public async ValueTask<MessageDto> Handle(SendMessageCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty) throw new UnauthorizedException("no current user").Localized("Error.NoCurrentUser");
        var currentUserId = userId.ToString();

        var channel = await db.Channels.FirstOrDefaultAsync(c => c.Id == cmd.ChannelId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("Channel not found.").Localized<ChatResources>("Chat.ChannelNotFound");

        channel.RequireMember(currentUserId);

        Message? parent = null;
        if (cmd.ParentMessageId is { } parentId)
        {
            parent = await db.Messages.FirstOrDefaultAsync(m => m.Id == parentId, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new NotFoundException("Parent message not found.")
                    .Localized<ChatResources>("Chat.ParentMessageNotFound");
            if (parent.ChannelId != channel.Id)
            {
                throw new CustomException("Parent message belongs to a different channel.", (IEnumerable<string>?)null, HttpStatusCode.BadRequest)
                    .Localized<ChatResources>("Chat.ParentMessageDifferentChannel");
            }
            if (parent.ParentMessageId.HasValue)
            {
                // 1-level deep only per spec.
                throw new CustomException("Cannot reply to a reply — threads are single-level only.", (IEnumerable<string>?)null, HttpStatusCode.BadRequest)
                    .Localized<ChatResources>("Chat.CannotReplyToReply");
            }
        }

        // Parse @username tokens to user ids; self-mentions and unresolved tokens are dropped silently.
        // Only resolved *other* users attach as MessageMention rows + fire an event. Body may be empty.
        var rawMatches = MentionParser.Parse(cmd.Body ?? string.Empty);
        var distinctNames = rawMatches.Select(m => m.Username)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var resolved = distinctNames.Length == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : (Dictionary<string, string>)await mentionResolver
                .ResolveUserIdsAsync(distinctNames, cancellationToken)
                .ConfigureAwait(false);

        var parsedMentions = new List<Message.ParsedMention>();
        var notifyUserIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var match in rawMatches)
        {
            if (!resolved.TryGetValue(match.Username, out var mentionedUserId)) continue;
            if (string.Equals(mentionedUserId, currentUserId, StringComparison.Ordinal)) continue;
            parsedMentions.Add(new Message.ParsedMention(mentionedUserId, match.StartIndex, match.Length));
            notifyUserIds.Add(mentionedUserId);
        }

        var message = Message.Create(channel.Id, currentUserId, cmd.Body, parent?.Id, parsedMentions);
        await ChatMessageWriteTransaction.PersistAsync(db, channel.Id, currentUserId, async ct =>
        {
            if (cmd.Attachments is { Count: > 0 } attachments)
                await AddAttachmentsAsync(message, attachments, ct).ConfigureAwait(false);
            db.Messages.Add(message);
            parent?.IncrementReplyCount();
            channel.TouchLastMessage(DateTime.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        var dto = message.ToDto();
        await realtime.PublishAsync(channel.Id, cancellationToken).ConfigureAwait(false);

        // One integration event per distinct mentioned user. Notifications module subscribes.
        //
        // Deliberately still on the bus, not the outbox (the documented exception to
        // .agents/rules/eventing.md): the Notifications handler writes the row AND pushes it over
        // SignalR, and a mention that lands in the bell up to OutboxDispatchIntervalSeconds after
        // the message appears in the channel reads as broken. Durability matters less here than
        // anywhere else in the kit — the message itself is already persisted and visible, so a lost
        // notification costs a badge, not data. Every other publish in the kit goes via the outbox.
        if (notifyUserIds.Count > 0)
        {
            var correlationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString();
            var tenantId = currentUser.GetTenant();
            foreach (var mentionedUserId in notifyUserIds)
            {
                await eventBus.PublishAsync(
                    new MentionedInChannelIntegrationEvent(
                        Id: Guid.NewGuid(),
                        OccurredOnUtc: DateTime.UtcNow,
                        TenantId: tenantId,
                        CorrelationId: correlationId,
                        Source: "Chat",
                        ChannelId: channel.Id,
                        ChannelName: null,
                        MessageId: message.Id,
                        AuthorUserId: currentUserId,
                        MentionedUserId: mentionedUserId,
                        BodyPreview: string.Empty),
                    cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return dto;
    }

    private async Task AddAttachmentsAsync(Message message, IReadOnlyList<SendMessageAttachmentInput> attachments,
        CancellationToken cancellationToken)
    {
        var ids = attachments.Select(a => a.FileAssetId.GetValueOrDefault()).ToArray();
        try
        {
            var assets = await files.ReadForCommitAsync(ChatChannelFileAccessPolicy.OwnerTypeName,
                message.ChannelId, ids, cancellationToken).ConfigureAwait(false);
            // Preserve the request's order, using only metadata from the authorized Files rows.
            foreach (var id in ids)
            {
                var asset = assets[id];
                message.AddAttachment(id, string.Empty, asset.ContentType, asset.OriginalFileName, asset.SizeBytes);
            }
        }
        catch (NotFoundException error)
        {
            throw new NotFoundException("Attachment unavailable.", error).Localized<ChatResources>("Chat.AttachmentUnavailable");
        }
    }
}
