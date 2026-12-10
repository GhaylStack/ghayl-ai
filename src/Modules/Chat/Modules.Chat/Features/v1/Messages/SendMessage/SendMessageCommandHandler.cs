using System.Diagnostics;
using System.Net;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Chat.Authorization;
using GhaylAI.Modules.Chat.Contracts.Events;
using GhaylAI.Modules.Chat.Contracts.v1.Commands;
using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Chat.Domain;
using GhaylAI.Modules.Chat.Features.v1.Internal;
using GhaylAI.Modules.Chat.Localization;
using GhaylAI.Modules.Chat.Services;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Contracts.v1.Queries;
using Mediator;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Chat.Features.v1.Messages.SendMessage;

public sealed class SendMessageCommandHandler(
    ChatDbContext db,
    ICurrentUser currentUser,
    IHubContext<AppHub> hub,
    IMentionResolver mentionResolver,
    IEventBus eventBus,
    IMediator mediator)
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
        foreach (var att in cmd.Attachments ?? Array.Empty<SendMessageAttachmentInput>())
        {
            var asset = await RequireAttachmentAsync(att.FileAssetId, channel.Id, cancellationToken).ConfigureAwait(false);
            message.AddAttachment(asset.Id, string.Empty, asset.ContentType, asset.OriginalFileName, asset.SizeBytes);
        }

        db.Messages.Add(message);

        if (parent is not null)
        {
            parent.IncrementReplyCount();
        }
        channel.TouchLastMessage(DateTime.UtcNow);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var dto = message.ToDto();
        await hub.Clients.Group($"channel:{channel.Id}")
            .SendAsync("ChatMessageCreated", dto, cancellationToken)
            .ConfigureAwait(false);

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
            var preview = MakePreview(message.Body ?? string.Empty);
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
                        ChannelName: channel.Name,
                        MessageId: message.Id,
                        AuthorUserId: currentUserId,
                        MentionedUserId: mentionedUserId,
                        BodyPreview: preview),
                    cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return dto;
    }

    private async Task<FileAssetDto> RequireAttachmentAsync(Guid? fileAssetId, Guid channelId, CancellationToken cancellationToken)
    {
        // The upload belongs to a particular channel. Never publish client-supplied
        // names, types, sizes or URLs as if they came from the authorized Files record.
        if (fileAssetId is not { } id || id == Guid.Empty ||
            db.TenantInfo?.Id is not { Length: > 0 } tenant ||
            !string.Equals(currentUser.GetTenant(), tenant, StringComparison.Ordinal))
            throw MissingAttachment();

        FileAssetDto asset;
        try
        {
            asset = await mediator.Send(new GetFileMetadataQuery(id), cancellationToken).ConfigureAwait(false);
        }
        catch (NotFoundException error)
        {
            throw new NotFoundException("Attachment unavailable.", error).Localized<ChatResources>("Chat.AttachmentUnavailable");
        }
        if (asset.Id != id || asset.Visibility != Visibility.Private || asset.Status != FileAssetStatus.Available || asset.DeletedOnUtc.HasValue ||
            !string.Equals(asset.OwnerType, ChatChannelFileAccessPolicy.OwnerTypeName, StringComparison.OrdinalIgnoreCase) ||
            asset.OwnerId != channelId)
            throw MissingAttachment();
        return asset;
    }

    private static CustomException MissingAttachment()
        => new NotFoundException("Attachment unavailable.").Localized<ChatResources>("Chat.AttachmentUnavailable");

    /// <summary>Truncate the body for inbox display. Keeps things to a single line, &lt;= 140 chars.</summary>
    private static string MakePreview(string body)
    {
        var collapsed = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        const int max = 140;
        if (collapsed.Length <= max) return collapsed;
        return string.Concat(collapsed.AsSpan(0, max - 1), "…"); // … ellipsis
    }
}
