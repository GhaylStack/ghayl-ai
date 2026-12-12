using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Workflows.Domain;

public sealed class WorkflowDelegation : AggregateRoot<Guid>, IAuditableEntity
{
    public WorkflowDelegation() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid UnitId { get; internal set; }
    public Guid GrantorId { get; internal set; }
    public Guid DelegateId { get; internal set; }
    public string Permission { get; internal set; } = default!;
    public DateTimeOffset StartsAt { get; internal set; }
    public DateTimeOffset EndsAt { get; internal set; }
    public DateTimeOffset? RevokedAt { get; internal set; }
    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
