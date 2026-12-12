using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Workflows.Domain;

public sealed class WorkflowDecision : AggregateRoot<Guid>, IAuditableEntity
{
    public WorkflowDecision() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid RequestId { get; internal set; }
    public int Revision { get; internal set; }
    public string Action { get; internal set; } = default!;
    public string Status { get; internal set; } = default!;
    public int Step { get; internal set; }
    public Guid ActorId { get; internal set; }
    public Guid? GrantorId { get; internal set; }
    public Guid? DelegationId { get; internal set; }
    public string? Comment { get; internal set; }
    public DateTimeOffset At { get; internal set; }
    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
