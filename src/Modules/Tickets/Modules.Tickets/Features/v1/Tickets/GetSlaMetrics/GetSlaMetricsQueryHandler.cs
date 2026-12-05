using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Data;
using GhaylAI.Modules.Tickets.Sla;
using Microsoft.EntityFrameworkCore;
using Mediator;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using GhaylAI.Modules.Tickets.Domain;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.GetSlaMetrics;

public sealed class GetSlaMetricsQueryHandler(TicketServiceLevels sla, TicketsDbContext db) : IQueryHandler<GetSlaMetricsQuery, SlaMetricsDto>
{
    public async ValueTask<SlaMetricsDto> Handle(GetSlaMetricsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = sla.Now;
        var visible = await sla.VisibleAsync(cancellationToken).ConfigureAwait(false);
        var tickets = await visible.GroupBy(t => 1).Select(g => new { Covered = g.Count(t => t.SlaPolicyId != null),
            Uncovered = g.Count(t => t.SlaPolicyId == null) }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var targets = await db.SlaTargets.Where(a => visible.Any(t => t.Id == a.TicketId)).GroupBy(a => a.Kind)
            .Select(g => new { Kind = g.Key, Met = g.Count(a => a.ActualAtUtc <= a.DueAtUtc && a.BreachedAtUtc == null),
                Breached = g.Count(a => a.BreachedAtUtc != null || (a.ActualAtUtc ?? now) > a.DueAtUtc),
                Escalated = g.Count(a => a.Escalation == "Escalated"), Waiting = g.Count(a => a.Escalation == "AwaitingRecipient") })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var response = targets.Find(t => t.Kind == SlaTarget.Response);
        var resolution = targets.Find(t => t.Kind == SlaTarget.Resolution);
        return new SlaMetricsDto(tickets?.Covered ?? 0, tickets?.Uncovered ?? 0, response?.Met ?? 0, response?.Breached ?? 0,
            resolution?.Met ?? 0, resolution?.Breached ?? 0, targets.Sum(t => t.Escalated), targets.Sum(t => t.Waiting), now);
    }
}
