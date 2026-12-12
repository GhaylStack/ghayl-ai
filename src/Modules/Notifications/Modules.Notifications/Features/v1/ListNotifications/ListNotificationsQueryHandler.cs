using System.Collections.ObjectModel;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Notifications.Contracts.v1.DTOs;
using GhaylAI.Modules.Notifications.Contracts.v1.Queries;
using GhaylAI.Modules.Notifications.Data;
using GhaylAI.Modules.Notifications.Domain;
using GhaylAI.Modules.Notifications.Features.v1.Internal;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Notifications.Features.v1.ListNotifications;

public sealed class ListNotificationsQueryHandler(
    NotificationsDbContext db,
    ICurrentUser currentUser,
    IUserChannelLookup channels)
    : IQueryHandler<ListNotificationsQuery, ReadOnlyCollection<NotificationDto>>
{
    public async ValueTask<ReadOnlyCollection<NotificationDto>> Handle(ListNotificationsQuery q, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(q);
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty)
        {
            throw new UnauthorizedException("no current user").Localized("Error.NoCurrentUser");
        }
        var currentUserId = userId.ToString();

        int page = Math.Max(1, q.Page);
        int pageSize = Math.Clamp(q.PageSize, 1, 200);

        var query = db.Notifications.AsNoTracking()
            .Where(n => n.UserId == currentUserId);

        if (q.UnreadOnly)
        {
            query = query.Where(n => n.ReadAtUtc == null);
        }

        var rows = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Skip(PaginationExtensions.GetOffset(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        HashSet<Guid>? channelIds = null;
        if (db.TenantInfo?.Id is { Length: > 0 } tenant &&
            string.Equals(currentUser.GetTenant(), tenant, StringComparison.Ordinal) &&
            rows.Exists(n => n.Type == ChatMentionNotification.Type && n.Link is not null))
        {
            var memberships = await channels.ListMyChannelIdsAsync(currentUserId, cancellationToken).ConfigureAwait(false);
            channelIds = memberships.ToHashSet();
        }

        return rows.Select(n => n.ToDto(channelIds)).ToList().AsReadOnly();
    }
}
