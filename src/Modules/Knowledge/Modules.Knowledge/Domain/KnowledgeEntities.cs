using GhaylAI.Modules.Auditing.Contracts;

namespace GhaylAI.Modules.Knowledge.Domain;

public sealed class KnowledgeCollectionRecord : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid OwnerId { get; internal set; }
    public string Name { get; internal set; } = string.Empty;
    public string Description { get; internal set; } = string.Empty;
    public string Visibility { get; internal set; } = "private";
    public int Revision { get; internal set; } = 1;
    public DateTimeOffset CreatedOnUtc { get; internal set; }
}

public sealed class KnowledgeCollectionMember : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid CollectionId { get; internal set; }
    public Guid UserId { get; internal set; }
}

public sealed class KnowledgeDocument : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid CollectionId { get; internal set; }
    public string Title { get; internal set; } = string.Empty;
    public string FileName { get; internal set; } = string.Empty;
    public string ContentType { get; internal set; } = string.Empty;
    public int Version { get; internal set; } = 1;
    public string ContentHash { get; internal set; } = string.Empty;
    public DateTimeOffset CreatedOnUtc { get; internal set; }
    public DateTimeOffset UpdatedOnUtc { get; internal set; }
}

public sealed class KnowledgeChunk : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid DocumentId { get; internal set; }
    public int DocumentVersion { get; internal set; }
    public int Ordinal { get; internal set; }
    public string Text { get; internal set; } = string.Empty;
    public int? PageNumber { get; internal set; }
    public string Section { get; internal set; } = string.Empty;
}

public sealed class KnowledgeConversation : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid OwnerId { get; internal set; }
    public Guid? CollectionId { get; internal set; }
    public string Title { get; internal set; } = string.Empty;
    public DateTimeOffset UpdatedOnUtc { get; internal set; }
}

public sealed class KnowledgeMessage : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid ConversationId { get; internal set; }
    public string Question { get; internal set; } = string.Empty;
    public string Answer { get; internal set; } = string.Empty;
    public string Task { get; internal set; } = "answer";
    public string CitationsJson { get; internal set; } = "[]";
    public string EvidenceDependenciesJson { get; internal set; } = "[]";
    public DateTimeOffset CreatedOnUtc { get; internal set; }
}

