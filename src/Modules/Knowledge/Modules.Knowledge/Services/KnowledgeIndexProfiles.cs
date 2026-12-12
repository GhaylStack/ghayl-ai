using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeIndexProfiles(IHttpClientFactory http, IOptions<KnowledgeOptions> options)
{
    internal const string HttpClientName = "KnowledgeIndexEmbedding";

    internal IndexProfile Get(string slot)
    {
        EmbeddingOptions? settings = slot switch
        {
            "primary" => options.Value.Embedding,
            "candidate" => options.Value.IndexCandidateEmbedding,
            _ => throw KnowledgeValidation.Invalid("Select the primary or candidate index profile."),
        };
        if (settings?.ModelArtifactSha256 is not { Length: 64 } sha ||
            sha.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            !string.Equals(settings.Model, "ghayl-embed-" + sha, StringComparison.Ordinal) ||
            settings.Endpoint is not { IsAbsoluteUri: true, IsLoopback: true } || settings.AllowRemoteEndpoint)
            throw KnowledgeValidation.Unavailable("An index profile needs a loopback model endpoint and a pinned artifact alias.");

        var client = new LocalEmbeddingClient(http.CreateClient(HttpClientName),
            Options.Create(new KnowledgeOptions { Embedding = settings }));
        return new IndexProfile(client, client.CacheIdentity, sha, settings.Dimensions);
    }

    internal IndexProfile ForStaging(string slot, string? expectedArtifactSha256, int? expectedDimensions)
    {
        if (expectedArtifactSha256 is null && expectedDimensions is null) return Get(slot);
        const string changed = "The index profile changed. Refresh status before staging.";
        IndexProfile profile;
        try
        {
            profile = Get(slot);
        }
        catch (CustomException ex) when (ex.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
        {
            // A reviewed slot that is no longer configured is also stale.
            throw KnowledgeValidation.Conflict(changed);
        }
        if (!string.Equals(profile.ArtifactSha256, expectedArtifactSha256, StringComparison.Ordinal) ||
            profile.Dimensions != expectedDimensions)
            throw KnowledgeValidation.Conflict(changed);
        return profile;
    }

    // Reuse the exact local configuration checks without contacting either model.
    internal Dictionary<string, IndexProfile> Configured()
    {
        var configured = new Dictionary<string, IndexProfile>(StringComparer.Ordinal);
        foreach (string slot in new[] { "primary", "candidate" })
        {
            var settings = slot == "primary" ? options.Value.Embedding : options.Value.IndexCandidateEmbedding;
            if (string.IsNullOrEmpty(settings?.ModelArtifactSha256)) continue;
            try
            {
                configured.Add(slot, Get(slot));
            }
            catch (CustomException ex) when (ex.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            {
                // An absent or invalid slot must not hide retained generations from the operator.
            }
        }
        return configured;
    }

    internal IndexProfile Resolve(KnowledgeIndexGeneration generation)
    {
        foreach (string slot in new[] { "primary", "candidate" })
        {
            var settings = slot == "primary" ? options.Value.Embedding : options.Value.IndexCandidateEmbedding;
            if (!string.Equals(settings?.ModelArtifactSha256, generation.ArtifactSha256, StringComparison.Ordinal)) continue;
            var profile = Get(slot);
            if (profile.Dimensions == generation.Dimensions &&
                string.Equals(profile.Identity, generation.Identity, StringComparison.Ordinal))
                return profile;
        }
        throw KnowledgeValidation.Unavailable("The configured embedding profiles do not match the active index generation.");
    }

    internal static Task<KnowledgeIndexGeneration?> ReadActiveAsync(KnowledgeDbContext db, string tenant, CancellationToken ct)
        => (from head in db.IndexHeads.AsNoTracking()
            join generation in db.IndexGenerations.AsNoTracking()
                on new { head.TenantId, Id = head.GenerationId } equals new { generation.TenantId, generation.Id }
            where head.TenantId == tenant
            select generation).SingleOrDefaultAsync(ct);

    internal sealed record IndexProfile(IKnowledgeEmbeddingClient Client, string Identity, string ArtifactSha256, int Dimensions);
}