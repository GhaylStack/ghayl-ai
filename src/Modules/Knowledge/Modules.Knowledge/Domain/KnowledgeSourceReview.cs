using GhaylAI.Modules.Auditing.Contracts;

namespace GhaylAI.Modules.Knowledge.Domain;

// The review record is the audit trail. No copies of document text or titles enter the generic audit log.
internal sealed class KnowledgeSourceReview : IAuditExempt
{
    public required string TenantId { get; init; }
    public Guid DocumentId { get; init; }
    public int Version { get; init; }
    public required string ContentHash { get; init; }
    public Guid SubmittedBy { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public string? Decision { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public Guid? WithdrawnBy { get; set; }
    public DateTimeOffset? WithdrawnAt { get; set; }
}
