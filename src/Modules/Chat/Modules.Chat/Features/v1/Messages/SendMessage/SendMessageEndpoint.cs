using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Web.Idempotency;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Chat.Contracts.Authorization;
using GhaylAI.Modules.Chat.Contracts.v1.Commands;
using GhaylAI.Modules.Chat.Localization;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GhaylAI.Modules.Chat.Features.v1.Messages.SendMessage;

public static class SendMessageEndpoint
{
    internal static RouteHandlerBuilder MapSendMessageEndpoint(this IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/channels/{id:guid}/messages",
                async (Guid id, [FromBody] SendMessageBody body, IMediator mediator, CancellationToken cancellationToken) =>
                    Results.Ok(await mediator.Send(
                        new SendMessageCommand(id, body.Body, body.ParentMessageId, body.Attachments ?? []),
                        cancellationToken)))
            .WithName("SendMessage")
            .WithSummary("Send a message to a channel — supports replies (parentMessageId) and attachments")
            .RequirePermission(ChatPermissions.Messages.Send)
            // Recheck membership before the idempotency filter can serve a cached send result.
            .AddEndpointFilter(async (invocation, next) =>
            {
                var http = invocation.HttpContext;
                var currentUser = http.RequestServices.GetRequiredService<ICurrentUser>();
                var memberships = http.RequestServices.GetRequiredService<IChannelMembershipChecker>();
                if (!await memberships.IsMemberAsync(invocation.GetArgument<Guid>(0), currentUser.GetUserId().ToString(),
                    http.RequestAborted).ConfigureAwait(false))
                    throw new NotFoundException("Channel not found.").Localized<ChatResources>("Chat.ChannelNotFound");
                return await next(invocation).ConfigureAwait(false);
            })
            .WithIdempotency();

    public sealed record SendMessageBody(
        string? Body,
        Guid? ParentMessageId,
        IReadOnlyList<SendMessageAttachmentInput>? Attachments);
}
