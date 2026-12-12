using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Organizations.Domain;

public sealed class OrganizationUnitType : AggregateRoot<Guid>, IAuditableEntity
{
    public OrganizationUnitType() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public string Name { get; internal set; } = default!;
    public string? ArabicName { get; internal set; }

    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
