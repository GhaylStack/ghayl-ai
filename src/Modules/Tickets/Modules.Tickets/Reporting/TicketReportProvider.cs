using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Tickets.Contracts.Authorization;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using GhaylAI.Modules.Tickets.Sla;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Tickets.Reporting;

public sealed class TicketReportProvider(TicketServiceLevels sla) : IReportDataProvider
{
    public string Id => "tickets";
    public IReadOnlyList<string> Permissions { get; } = [TicketsPermissions.Tickets.View];

    public async Task<ReportResult> ReadAsync(ReportParameters parameters, ReportWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(window);
        var query = (await sla.VisibleAsync(cancellationToken).ConfigureAwait(false)).AsNoTracking();
        if (parameters.UnitId.HasValue) query = query.Where(t => t.SlaUnitId == parameters.UnitId);
        if (parameters.FromUtc is { } from) query = query.Where(t => t.CreatedAtUtc >= from);
        if (parameters.UntilUtc is { } until) query = query.Where(t => t.CreatedAtUtc < until);
        if (Enum.TryParse<TicketStatus>(parameters.Status, out var status)) query = query.Where(t => t.Status == status);
        if (Enum.TryParse<TicketPriority>(parameters.Priority, out var priority)) query = query.Where(t => t.Priority == priority);
        long count = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = await query.OrderByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Id).Skip(window.Offset).Take(window.Size)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var now = sla.Now;
        var rows = page.Select(t =>
        {
            var targets = t.SlaTargets.Select(s => s.ToDto(now)).ToList();
            var response = targets.Find(s => s.Kind == "FirstResponse");
            var resolution = targets.Find(s => s.Kind == "Resolution");
            return new object?[] { t.Number, t.Status.ToString(), t.Priority.ToString(), t.CreatedAtUtc,
                response?.DueAtUtc, response?.ActualAtUtc, response?.Status, response?.Escalation,
                resolution?.DueAtUtc, resolution?.ActualAtUtc, resolution?.Status, resolution?.Escalation };
        }).ToList();
        return new(rows, count, []);
    }
}
