using GhaylAI.Modules.Tickets.Contracts.Dtos;

namespace GhaylAI.Modules.Tickets.Domain;

public sealed class SlaPolicy
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = default!;
    public string Category { get; internal set; } = default!;
    public TicketPriority Priority { get; internal set; }
    public string Name { get; internal set; } = default!;
    public int Version { get; internal set; }
    public bool Current { get; internal set; }
    public bool Active { get; internal set; }
    public int FirstResponseMinutes { get; internal set; }
    public int ResolutionMinutes { get; internal set; }
    public Guid UnitId { get; internal set; }
    public bool Escalate { get; internal set; }
    public Guid? FallbackUserId { get; internal set; }
    public Guid ChangedBy { get; internal set; }
    public DateTime ChangedAtUtc { get; internal set; }
}
