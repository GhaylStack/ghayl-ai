namespace GhaylAI.Modules.Tickets.Domain;

public sealed class SlaHistory
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = default!;
    public Guid TicketId { get; internal set; }
    public string Action { get; internal set; } = default!;
    public string? Target { get; internal set; }
    public DateTime AtUtc { get; internal set; }
    public Guid? ActorId { get; internal set; }
    public Guid? RecipientId { get; internal set; }
}
