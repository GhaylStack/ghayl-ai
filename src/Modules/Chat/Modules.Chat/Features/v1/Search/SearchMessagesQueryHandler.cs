using System.Collections.ObjectModel;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Persistence;
using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Chat.Contracts.v1.Queries;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Chat.Features.v1.Internal;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Chat.Features.v1.Search;

public sealed class SearchMessagesQueryHandler(
    ChatDbContext db,
    ICurrentUser currentUser,
    IMediator mediator)
    : IQueryHandler<SearchMessagesQuery, ReadOnlyCollection<MessageDto>>
{
    public async ValueTask<ReadOnlyCollection<MessageDto>> Handle(
        SearchMessagesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty) throw new UnauthorizedException("no current user").Localized("Error.NoCurrentUser");
        var currentUserId = userId.ToString();

        int page = Math.Max(1, query.Page);
        int pageSize = Math.Clamp(query.PageSize, 1, 100);

        var tenantId = db.TenantInfo?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Array.Empty<MessageDto>().AsReadOnly();

        // Materialize membership once inside PostgreSQL. A direct join can repeat
        // the GIN scan for every channel. Scope both sides before ranking and paging.
        int offset = PaginationExtensions.GetOffset(page, pageSize);
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT m."Id" AS "Value"
            FROM chat."Messages" AS m
            WHERE m."TenantId" = {tenantId} AND m."DeletedAtUtc" IS NULL
              AND (CAST({query.ChannelId} AS uuid) IS NULL OR m."ChannelId" = CAST({query.ChannelId} AS uuid))
              AND m."ChannelId" = ANY(ARRAY(
                  SELECT c."Id"
                  FROM chat."Channels" AS c
                  JOIN chat."ChannelMembers" AS cm
                    ON cm."ChannelId" = c."Id" AND cm."TenantId" = c."TenantId"
                  WHERE c."TenantId" = {tenantId} AND NOT c."IsDeleted" AND cm."UserId" = {currentUserId}
              ))
              AND m."BodyTsv" @@ websearch_to_tsquery('english', {query.Q})
            ORDER BY ts_rank(m."BodyTsv", websearch_to_tsquery('english', {query.Q})) DESC, m."Id" DESC
            LIMIT {pageSize} OFFSET {offset}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (ids.Count == 0) return Array.Empty<MessageDto>().AsReadOnly();

        // Recheck visibility during hydration in case membership changed between reads.
        var channels = db.Channels.Where(c => c.Members.Any(m => m.UserId == currentUserId));
        var rows = await db.Messages.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && channels.Select(c => c.Id).Contains(m.ChannelId) && m.DeletedAtUtc == null)
            .Include(m => m.Attachments)
            .Include(m => m.Mentions)
            .Include(m => m.Reactions)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (rows.Count == 0) return Array.Empty<MessageDto>().AsReadOnly();

        var byId = rows.ToDictionary(m => m.Id);
        var dtos = ids.Where(byId.ContainsKey).Select(id => byId[id].ToDto()).ToList();
        var resolved = await ChatAttachmentUrls.ResolveAsync(dtos, mediator, cancellationToken).ConfigureAwait(false);
        return resolved.AsReadOnly();
    }
}
