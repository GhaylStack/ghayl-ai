using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Organizations.Domain;

public sealed class OrganizationChange : AggregateRoot<Guid>, IAuditableEntity
{
    public OrganizationChange() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid OrganizationUnitId { get; internal set; }
    public string Action { get; internal set; } = default!;
    public Guid? SubjectId { get; internal set; }
    public Guid? PreviousParentId { get; internal set; }
    public Guid? NewParentId { get; internal set; }

    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
