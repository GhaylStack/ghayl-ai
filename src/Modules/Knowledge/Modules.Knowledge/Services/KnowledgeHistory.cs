using System.Text.Json;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed record KnowledgeSourceDependency(Guid DocumentId, int DocumentVersion, Guid ChunkId);

internal static class KnowledgeHistory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Stages copied-text erasure in the same SaveChanges transaction as the source mutation.</summary>
    internal static async Task StageDocumentPurgeAsync(KnowledgeDbContext db, IReadOnlySet<Guid> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0) return;
        // BaseDbContext applies the current tenant filter. All owners' dependent turns must be purged,
        // including evidence the model received but did not include in its final citation list.
        await foreach (var message in db.Messages.Where(m => m.Answer != string.Empty || m.CitationsJson != "[]")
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

