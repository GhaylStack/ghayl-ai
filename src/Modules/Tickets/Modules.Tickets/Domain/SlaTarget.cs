using GhaylAI.Modules.Tickets.Contracts.Dtos;

namespace GhaylAI.Modules.Tickets.Domain;

public sealed class SlaTarget
{
    public const string Response = "FirstResponse";
    public const string Resolution = "Resolution";
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = default!;
    public Guid TicketId { get; internal set; }
    public string Kind { get; internal set; } = default!;
    public DateTime DueAtUtc { get; internal set; }
    public DateTime? ActualAtUtc { get; private set; }
    public DateTime? BreachedAtUtc { get; internal set; }
    public DateTime? NextCheckAtUtc { get; internal set; }
    public string Escalation { get; internal set; } = "None";
    public Guid? RecipientId { get; internal set; }

    internal void Complete(DateTime now)
    {
        ActualAtUtc = now;
        if (now <= DueAtUtc && BreachedAtUtc is null) NextCheckAtUtc = null;
    }

    internal void Resume()
    {
        ActualAtUtc = null;
        if (BreachedAtUtc is null) NextCheckAtUtc = DueAtUtc;
    }

    internal SlaTargetDto ToDto(DateTime now)
    {
        string status = ActualAtUtc.HasValue ? "Met" : "Pending";
        if (BreachedAtUtc.HasValue || (ActualAtUtc ?? now) > DueAtUtc) status = "Breached";
        return new(Kind, DueAtUtc, ActualAtUtc, status, BreachedAtUtc, Escalation, RecipientId);
    }
}
