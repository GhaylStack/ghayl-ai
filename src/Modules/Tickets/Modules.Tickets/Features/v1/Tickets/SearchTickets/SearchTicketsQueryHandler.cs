using GhaylAI.Modules.Tickets.Sla;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Data;
using GhaylAI.Modules.Tickets.Domain;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.SearchTickets;

public sealed class SearchTicketsQueryHandler(TicketsDbContext dbContext, TicketServiceLevels sla)
    : IQueryHandler<SearchTicketsQuery, PagedResponse<TicketDto>>
{
    public async ValueTask<PagedResponse<TicketDto>> Handle(SearchTicketsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        int page = query.PageNumber < 1 ? 1 : query.PageNumber;
        int size = query.PageSize is < 1 or > 200 ? 20 : query.PageSize;

        var visible = await sla.VisibleAsync(cancellationToken).ConfigureAwait(false);
        var now = sla.Now;
        var q = visible.AsNoTracking().AsQueryable();

        if (query.OverdueOnly)
            q = q.Where(t => t.SlaTargets.Any(a => a.ActualAtUtc == null && a.DueAtUtc < now));

        if (query.Status is { } status)
        {
            q = q.Where(t => t.Status == status);
        }
        if (query.Priority is { } priority)
        {
            q = q.Where(t => t.Priority == priority);
        }
        if (query.AssignedToUserId is { } assignee)
        {
            q = q.Where(t => t.AssignedToUserId == assignee);
        }
        if (query.ReporterUserId is { } reporter)
        {
            q = q.Where(t => t.ReporterUserId == reporter);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string term = query.Search.Trim();
            q = q.Where(t =>
                EF.Functions.ILike(t.Title, $"%{term}%") ||
                EF.Functions.ILike(t.Number, $"%{term}%") ||
                (t.Description != null && EF.Functions.ILike(t.Description, $"%{term}%")));
        }

        q = ApplySort(q, query.SortBy, query.SortDir);

        long total = await q.LongCountAsync(cancellationToken).ConfigureAwait(false);

        // Project with comment count via subquery so we don't have to
        // materialize the comments collection just to count it.
        var projected = await q
            .Skip(PaginationExtensions.GetOffset(page, size))
            .Take(size)
            .Select(t => new
            {
                Ticket = t,
                CommentCount = dbContext.TicketComments.Count(c => c.TicketId == t.Id),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PagedResponse<TicketDto>
        {
            Items = projected.Select(p => p.Ticket.ToDto(p.CommentCount, now)).ToList(),
            PageNumber = page,
            PageSize = size,
            TotalCount = total,
            TotalPages = (int)Math.Ceiling(total / (double)size)
        };
    }

    private static IQueryable<Ticket> ApplySort(IQueryable<Ticket> q, string? sortBy, string? sortDir)
    {
        bool desc = !string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
        return (sortBy?.ToUpperInvariant()) switch
        {
            "TITLE"    => desc ? q.OrderByDescending(t => t.Title)    : q.OrderBy(t => t.Title),
            "PRIORITY" => desc ? q.OrderByDescending(t => t.Priority) : q.OrderBy(t => t.Priority),
            "STATUS"   => desc ? q.OrderByDescending(t => t.Status)   : q.OrderBy(t => t.Status),
            "NUMBER"   => desc ? q.OrderByDescending(t => t.Number)   : q.OrderBy(t => t.Number),
            _ => desc ? q.OrderByDescending(t => t.CreatedAtUtc) : q.OrderBy(t => t.CreatedAtUtc),
        };
    }
}
