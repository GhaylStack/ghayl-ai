using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Organizations.Domain;

public sealed class OrganizationUnit : AggregateRoot<Guid>, IAuditableEntity
{
    public OrganizationUnit() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid? ParentId { get; internal set; }
    public Guid TypeId { get; internal set; }
    public string Code { get; internal set; } = default!;
    public string Name { get; internal set; } = default!;
    public string? ArabicName { get; internal set; }
    public string? Description { get; internal set; }
    public bool IsActive { get; internal set; }
    public int SortOrder { get; internal set; }

    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
