using GhaylAI.Modules.Auditing.Contracts;

namespace GhaylAI.Modules.Knowledge.Domain;

internal sealed class KnowledgeIndexGeneration : IAuditExempt
{
    public string TenantId { get; set; } = string.Empty;
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Identity { get; set; } = string.Empty;
    public string ArtifactSha256 { get; set; } = string.Empty;
    public int Dimensions { get; set; }
    public DateTimeOffset CreatedOnUtc { get; set; }
    public bool Published { get; set; }
}

internal sealed class KnowledgeIndexHead : IAuditExempt
{
    public string TenantId { get; set; } = string.Empty;
    public Guid GenerationId { get; set; }
}

internal sealed class KnowledgeIndexPassage : IAuditExempt
{
    public string TenantId { get; set; } = string.Empty;
    public Guid GenerationId { get; set; }
    public Guid ChunkId { get; set; }
    public byte[] Vectors { get; set; } = [];
}