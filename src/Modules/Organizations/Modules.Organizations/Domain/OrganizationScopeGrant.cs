using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Organizations.Domain;

public sealed class OrganizationScopeGrant : AggregateRoot<Guid>, IAuditableEntity
{
    public OrganizationScopeGrant() => Id = Guid.CreateVersion7();

    public string TenantId { get; internal set; } = default!;
    public Guid OrganizationUnitId { get; internal set; }
    public Guid UserId { get; internal set; }
    public string Permission { get; internal set; } = default!;
    public bool IncludeDescendants { get; internal set; }
    public DateTimeOffset ValidFromUtc { get; internal set; }
    public DateTimeOffset? ValidUntilUtc { get; internal set; }
    public DateTimeOffset? RevokedOnUtc { get; internal set; }

    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public string? CreatedBy { get; internal set; }
    public DateTimeOffset? LastModifiedOnUtc { get; internal set; }
    public string? LastModifiedBy { get; internal set; }
}
