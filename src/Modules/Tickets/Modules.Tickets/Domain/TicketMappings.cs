using GhaylAI.Modules.Tickets.Contracts.Dtos;

namespace GhaylAI.Modules.Tickets.Domain;

internal static class TicketMappings
{
    public static TicketDto ToDto(this Ticket t, int commentCount, DateTime now) => new(
        t.Id,
        t.Number,
        t.Title,
        t.Description,
        t.Status,
        t.Priority,
        t.ReporterUserId,
        t.AssignedToUserId,
        t.ResolutionNote,
        t.CreatedAtUtc,
        t.UpdatedAtUtc,
        t.ResolvedAtUtc,
        t.ClosedAtUtc,
        commentCount,
        t.DeletedOnUtc,
        t.DeletedBy,
        t.Category,
        t.SlaPolicyId is { } id ? new TicketSlaDto(id, t.SlaVersion!.Value, t.SlaUnitId!.Value,
            t.SlaTargets.OrderBy(x => x.Kind).Select(x => x.ToDto(now)).ToList()) : null);

    public static TicketCommentDto ToDto(this TicketComment c) => new(
        c.Id, c.TicketId, c.AuthorUserId, c.Body, c.CreatedAtUtc);
}
