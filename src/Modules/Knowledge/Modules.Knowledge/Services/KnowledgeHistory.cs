using System.Text.Json;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed record KnowledgeSourceDependency(Guid DocumentId, int DocumentVersion, Guid ChunkId);

internal static class KnowledgeHistory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Stages copied-text erasure in the same SaveChanges transaction as the source mutation.</summary>
    internal static Task StageDocumentPurgeAsync(KnowledgeDbContext db, IReadOnlySet<Guid> documentIds, CancellationToken ct)
        => StagePurgeAsync(db.Messages, documentIds, ct);

    internal static async Task StageAccessPurgeAsync(KnowledgeDbContext db, Guid collectionId,
        IQueryable<Guid> deniedConversations, CancellationToken ct)
    {
        // Conversation scope can be empty or span collections. Match actual evidence, including uncited pages.
        var documents = await db.Documents.Where(d => d.CollectionId == collectionId)
            .Select(d => d.Id).ToArrayAsync(ct).ConfigureAwait(false);
        await StagePurgeAsync(db.Messages.Where(m => deniedConversations.Contains(m.ConversationId)),
            documents.ToHashSet(), ct).ConfigureAwait(false);
    }

    private static async Task StagePurgeAsync(IQueryable<KnowledgeMessage> messages, IReadOnlySet<Guid> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0) return;
        await foreach (var message in messages.Where(m => m.Answer != string.Empty || m.CitationsJson != "[]")
            .AsAsyncEnumerable().WithCancellation(ct).ConfigureAwait(false))
        {
            var dependencies = JsonSerializer.Deserialize<KnowledgeSourceDependency[]>(message.EvidenceDependenciesJson, JsonOptions) ?? [];
            var citations = JsonSerializer.Deserialize<CitationDto[]>(message.CitationsJson, JsonOptions) ?? [];
            if (!dependencies.Any(d => documentIds.Contains(d.DocumentId)) && !citations.Any(c => documentIds.Contains(c.DocumentId))) continue;
            message.Answer = string.Empty;
            message.CitationsJson = "[]";
            // Keep identifiers only so old history still reports accessRevoked after deletion/replacement.
            message.EvidenceDependenciesJson = JsonSerializer.Serialize(dependencies
                .Concat(citations.Select(c => new KnowledgeSourceDependency(c.DocumentId, c.DocumentVersion, c.ChunkId))).Distinct(), JsonOptions);
        }
    }
}

