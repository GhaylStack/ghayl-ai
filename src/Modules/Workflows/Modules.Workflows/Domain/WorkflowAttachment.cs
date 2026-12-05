using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Workflows.Domain;

public sealed class WorkflowAttachment : AggregateRoot<Guid>, IAuditableEntity
{
    public WorkflowAttachment() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid RequestId { get; internal set; }
    public Guid FileId { get; internal set; }
    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
