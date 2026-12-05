using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Workflows.Domain;

public sealed class WorkflowDefinition : AggregateRoot<Guid>, IAuditableEntity
{
    public WorkflowDefinition() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid FamilyId { get; internal set; }
    public int Version { get; internal set; }
    public Guid UnitId { get; internal set; }
    public string Name { get; internal set; } = default!;
    public bool PreventSelfApproval { get; internal set; }
    public bool Active { get; internal set; }
    public string StepsJson { get; internal set; } = default!;
    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
