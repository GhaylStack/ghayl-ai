using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Ranks only currently authorized document revisions; embedding caches never grant access.</summary>
public sealed class HybridKnowledgeRetriever(KnowledgeDbContext db, KnowledgeAccess access,
    IKnowledgeEmbeddingClient embeddings, KnowledgeEmbeddingCache cache, IOptions<KnowledgeOptions> options,
    KnowledgeIndexProfiles? indexProfiles = null) : IKnowledgeRetriever
{
    private const int IndexedReadBatchSize = 16;

    public string Mode => ResolveMode(null, options.Value.Retrieval.Mode);

    public async Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string mode = ResolveMode(request.Mode, Mode);
        if (mode == "lexical")
            return await new LexicalKnowledgeRetriever(db, access).RetrieveAsync(request, cancellationToken).ConfigureAwait(false);
        string query = KnowledgeValidation.RequiredText(request.Query, 2000, "Query");
        if (request.Limit is < 1 or > 10) throw KnowledgeValidation.Invalid("Limit must be between 1 and 10.");
        var settings = options.Value.Retrieval;
        if (settings.MaxSemanticCandidates is < 1 or > 20_000 || !double.IsFinite(settings.MinimumSemanticScore) ||
            settings.MinimumSemanticScore is < 0 or > 1 || settings.SemanticTimeoutSeconds is < 1 or > 600)
            throw KnowledgeValidation.Unavailable("The semantic retrieval configuration is invalid.");

        // One deadline covers the whole semantic/hybrid retrieval, rather than
        // restarting the timeout for every candidate and tokenizer/embedding call.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.SemanticTimeoutSeconds));
        try
        {
            var result = await RetrieveSemanticAsync(request, query, mode, settings, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("The semantic search timed out. Select a smaller collection, use lexical search, or retry.");
        }
    }

    private async Task<IReadOnlyList<CitationDto>> RetrieveSemanticAsync(SearchRequest request, string query,
        string mode, RetrievalOptions settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string tenant = access.RequireTenant();
        if (request.CollectionId is { } collectionId)
            await access.RequireCollectionAsync(collectionId, false, cancellationToken).ConfigureAwait(false);
        var candidates = await ReadCandidatesAsync(request, settings.MaxSemanticCandidates, cancellationToken).ConfigureAwait(false);
        if (candidates.Length == 0) return [];
        var generation = await KnowledgeIndexProfiles.ReadActiveAsync(db, tenant, cancellationToken).ConfigureAwait(false);
        var queryClient = embeddings;
        if (generation is not null)
        {
            var profile = indexProfiles?.Resolve(generation)
                ?? throw KnowledgeValidation.Unavailable("The active index profile is unavailable.");
            queryClient = profile.Client;
            if (!await queryClient.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
                throw KnowledgeValidation.Unavailable("The active index profile is unavailable.");
        }
        var queryVector = await queryClient.EmbedQueryAsync(query, cancellationToken).ConfigureAwait(false);
        var terms = LexicalKnowledgeRetriever.Tokens(query).ToHashSet(StringComparer.Ordinal);
        var ranked = new List<RankedCandidate>(candidates.Length);
        // Bound stored vector bytes in memory while avoiding one database lookup per candidate.
        // Each batch comes exclusively from the actor's authorized current source selection.
        foreach (var batch in candidates.Chunk(IndexedReadBatchSize))
        {
            (int Dimensions, Dictionary<Guid, byte[]> Vectors)? indexed = generation is null
                ? null
                : (generation.Dimensions, await ReadIndexedVectorsAsync(generation, batch, cancellationToken).ConfigureAwait(false));
            foreach (var candidate in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vectors = indexed is { } persisted
                    ? await GetGenerationVectorsAsync(persisted.Dimensions, persisted.Vectors, candidate, queryClient, cancellationToken).ConfigureAwait(false)
                    : await GetVectorsAsync(tenant, candidate, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                double semantic = vectors.Max(vector => Cosine(queryVector, vector));
                double lexical = mode == "hybrid" ? LexicalKnowledgeRetriever.Score(terms, candidate.Text, candidate.Title) : 0;
                if (semantic >= settings.MinimumSemanticScore || lexical > 0)
                    ranked.Add(new(candidate, semantic, lexical));
            }
        }
        var selected = Rank(ranked, mode).Take(request.Limit).ToArray();
        var result = new List<CitationDto>(selected.Length);
        // Access may have changed while a cold index was being embedded. Recheck before returning any quote.
        foreach (var item in selected)
        {
            var candidate = item.Candidate;
            if (await access.CanReadCitationAsync(candidate.DocumentId, candidate.Version, candidate.Id, cancellationToken).ConfigureAwait(false))
                result.Add(ToCitation(candidate, result.Count + 1, item.Score));
        }
        return result;
    }

    private Task<Dictionary<Guid, byte[]>> ReadIndexedVectorsAsync(KnowledgeIndexGeneration generation,
        Candidate[] batch, CancellationToken ct)
    {
        Guid[] chunkIds = batch.Select(candidate => candidate.Id).ToArray();
        return db.IndexPassages.AsNoTracking()
            .Where(row => row.TenantId == generation.TenantId && row.GenerationId == generation.Id && chunkIds.Contains(row.ChunkId))
            .Select(row => new { row.ChunkId, row.Vectors })
            .ToDictionaryAsync(row => row.ChunkId, row => row.Vectors, ct);
    }

    private static async Task<IReadOnlyList<float[]>> GetGenerationVectorsAsync(int dimensions,
        Dictionary<Guid, byte[]> indexed, Candidate candidate, IKnowledgeEmbeddingClient client, CancellationToken ct)
    {
        if (indexed.TryGetValue(candidate.Id, out var bytes)) return KnowledgeIndexVectors.Unpack(bytes, dimensions);
        // Newly published sources can be searched before the operator persists their vectors.
        // Embed only in the already selected generation's exact profile. Never use the legacy cache here.
        return await client.EmbedPassageAsync(Passage(candidate), ct).ConfigureAwait(false);
    }

    internal static string ResolveMode(string? requested, string configured)
    {
        string mode = requested ?? configured;
        return mode is "lexical" or "semantic" or "hybrid" ? mode
            : throw KnowledgeValidation.Invalid("Retrieval mode must be lexical, semantic or hybrid.");
    }

    private async Task<Candidate[]> ReadCandidatesAsync(SearchRequest request, int maximum, CancellationToken ct)
    {
        var permitted = access.ReadableDocuments().Where(document => request.CollectionId == null || document.CollectionId == request.CollectionId);
        var candidates = await (from chunk in db.Chunks.AsNoTracking()
            join document in permitted.AsNoTracking() on chunk.DocumentId equals document.Id
            where chunk.DocumentVersion == document.Version
            orderby chunk.Id
            select new Candidate(chunk.Id, document.Id, document.Version, document.Title, document.FileName,
                chunk.Text, chunk.PageNumber, chunk.Section))
            .Take(maximum + 1).ToArrayAsync(ct).ConfigureAwait(false);
        if (candidates.Length > maximum)
            throw KnowledgeValidation.Invalid("This local semantic index is too large for a single request. Choose a smaller collection.");
        return candidates;
    }

    private async Task<IReadOnlyList<float[]>> GetVectorsAsync(string tenant, Candidate candidate, CancellationToken ct)
    {
        string passage = Passage(candidate);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passage)));
        string key = string.Create(CultureInfo.InvariantCulture,
            $"{tenant}:{candidate.DocumentId}:{candidate.Version}:{candidate.Id}:{digest}:{embeddings.CacheIdentity}");
        if (cache.TryGet(key, out var cached) && cached is not null) return cached;
        var vectors = await embeddings.EmbedPassageAsync(passage, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (vectors.Count == 0) throw KnowledgeValidation.Unavailable("The embedding service returned no passage vectors.");
        cache.Set(key, vectors);
        return vectors;
    }

    private static string Passage(Candidate candidate) => candidate.Title + "\n" + candidate.Text;

    private static IEnumerable<ScoredCandidate> Rank(List<RankedCandidate> candidates, string mode)
    {
        if (mode == "semantic") return candidates.OrderByDescending(item => item.Semantic).ThenBy(item => item.Candidate.Id)
            .Select(item => new ScoredCandidate(item.Candidate, Math.Round(item.Semantic, 6)));
        // E5 cosine scores are not probabilities. A small bounded lexical boost retains exact terminology
        // without allowing a weak word overlap to dominate strong cross-language semantic evidence.
        return candidates.Select(item => new ScoredCandidate(item.Candidate,
                Math.Round(item.Semantic + 0.08 * Math.Min(item.Lexical, 1), 6)))
            .OrderByDescending(item => item.Score).ThenBy(item => item.Candidate.Id);
    }

    internal static double Cosine(float[] left, float[] right)
    {
        if (left.Length == 0 || left.Length != right.Length)
            throw KnowledgeValidation.Unavailable("The embedding service returned inconsistent vector dimensions.");
        double product = 0, leftNorm = 0, rightNorm = 0;
        for (int index = 0; index < left.Length; index++)
        {
            if (!float.IsFinite(left[index]) || !float.IsFinite(right[index]))
                throw KnowledgeValidation.Unavailable("The embedding service returned invalid vector values.");
            product += (double)left[index] * right[index];
            leftNorm += (double)left[index] * left[index];
            rightNorm += (double)right[index] * right[index];
        }
        if (leftNorm == 0 || rightNorm == 0) throw KnowledgeValidation.Unavailable("The embedding service returned an empty vector.");
        return Math.Clamp(product / Math.Sqrt(leftNorm * rightNorm), -1, 1);
    }

    private static CitationDto ToCitation(Candidate candidate, int number, double score) =>
        new(number, candidate.DocumentId, candidate.Version, candidate.Title, candidate.FileName, candidate.Id,
            candidate.Page, candidate.Section, candidate.Text, score,
            $"/api/v1/knowledge/documents/{candidate.DocumentId}?version={candidate.Version.ToString(CultureInfo.InvariantCulture)}");

    private sealed record Candidate(Guid Id, Guid DocumentId, int Version, string Title, string FileName, string Text, int? Page, string Section);
    private sealed record RankedCandidate(Candidate Candidate, double Semantic, double Lexical);
    private sealed record ScoredCandidate(Candidate Candidate, double Score);
}
