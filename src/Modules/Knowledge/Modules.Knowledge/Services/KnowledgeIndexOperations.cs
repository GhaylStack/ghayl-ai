using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed class KnowledgeIndexOperations(KnowledgeDbContext db, KnowledgeAccess access,
    IUserRoleService userRoles, IGroupRoleService groupRoles, KnowledgeIndexProfiles profiles, KnowledgeIndexAdmission admission, TimeProvider clock)
{
    private const int MaximumChunks = 512;
    private const int BatchSize = 4;
    private const int MaximumGenerations = 3;

    internal async Task<IndexStatus> StatusAsync(CancellationToken ct)
    {
        string tenant = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        var configured = profiles.Configured();
        string[] identities = configured.Values.Select(profile => profile.Identity).ToArray();
        var generations = await db.IndexGenerations.AsNoTracking().Where(row => row.TenantId == tenant)
            .OrderByDescending(row => row.CreatedOnUtc)
            .Select(row => new IndexGenerationStatus(row.Id, row.ArtifactSha256, row.Dimensions, row.CreatedOnUtc, row.Published,
                identities.Contains(row.Identity),
                db.IndexPassages.Count(item => item.TenantId == tenant && item.GenerationId == row.Id)))
            .ToArrayAsync(ct).ConfigureAwait(false);
        var active = await ReadHeadAsync(tenant, ct).ConfigureAwait(false);
        int current = await CurrentChunks(tenant).CountAsync(ct).ConfigureAwait(false);
        return new(active, current, generations, configured.Select(pair =>
            new IndexSlotStatus(pair.Key, pair.Value.ArtifactSha256, pair.Value.Dimensions)).ToArray());
    }

    internal Task<Guid> BeginAsync(string profileSlot, CancellationToken ct)
        => BeginAsync(profileSlot, null, null, ct);

    internal async Task<Guid> BeginAsync(string profileSlot, string? expectedArtifactSha256, int? expectedDimensions, CancellationToken ct)
    {
        string tenant = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        // Probe and persist the same resolved profile that was checked against the operator's review.
        var profile = profiles.ForStaging(profileSlot, expectedArtifactSha256, expectedDimensions);
        await RequireProviderAsync(profile, ct).ConfigureAwait(false);
        _ = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        return await KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, async token =>
        {
            var generations = db.IndexGenerations.Where(row => row.TenantId == tenant);
            if (await generations.AnyAsync(row => !row.Published, token).ConfigureAwait(false))
                throw KnowledgeValidation.Conflict("Finish or cancel the existing staged index first.");
            if (await generations.CountAsync(token).ConfigureAwait(false) >= MaximumGenerations)
                throw KnowledgeValidation.Conflict("Prune an inactive generation before starting another build.");
            await RequireBoundedCorpusAsync(tenant, token).ConfigureAwait(false);
            var row = new KnowledgeIndexGeneration
            {
                TenantId = tenant, Identity = profile.Identity, ArtifactSha256 = profile.ArtifactSha256,
                Dimensions = profile.Dimensions, CreatedOnUtc = clock.GetUtcNow(),
            };
            db.IndexGenerations.Add(row);
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            return row.Id;
        }, ct).ConfigureAwait(false);
    }

    internal async Task<int> AdvanceAsync(Guid id, CancellationToken ct)
    {
        string tenant = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        if (!await admission.Gate.WaitAsync(0, ct).ConfigureAwait(false))
            throw KnowledgeValidation.Conflict("An index batch is already running on this application instance.");
        try
        {
            return await AdvanceBatchAsync(tenant, id, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("The index batch timed out. Use status to verify progress before retrying.");
        }
        finally
        {
            admission.Gate.Release();
        }
    }

    private async Task<int> AdvanceBatchAsync(string tenant, Guid id, CancellationToken ct)
    {
        var generation = await RequireGenerationAsync(tenant, id, ct).ConfigureAwait(false);
        await RequireBoundedCorpusAsync(tenant, ct).ConfigureAwait(false);
        var profile = profiles.Resolve(generation);
        var batch = await MissingChunks(tenant, id).OrderBy(chunk => chunk.Id).Take(BatchSize)
            .ToArrayAsync(ct).ConfigureAwait(false);
        if (batch.Length == 0) return 0;
        await RequireProviderAsync(profile, ct).ConfigureAwait(false);
        var prepared = new List<KnowledgeIndexPassage>(batch.Length);
        foreach (var chunk in batch)
        {
            var vectors = await profile.Client.EmbedPassageAsync(chunk.Title + "\n" + chunk.Text, ct).ConfigureAwait(false);
            prepared.Add(new KnowledgeIndexPassage
            {
                TenantId = tenant, GenerationId = id, ChunkId = chunk.Id,
                Vectors = KnowledgeIndexVectors.Pack(vectors, generation.Dimensions),
            });
        }
        await RequireProviderAsync(profile, ct).ConfigureAwait(false);
        _ = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        return await KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, async token =>
        {
            _ = await RequireGenerationAsync(tenant, id, token).ConfigureAwait(false);
            await RequireBoundedCorpusAsync(tenant, token).ConfigureAwait(false);
            Guid[] batchIds = prepared.Select(item => item.ChunkId).ToArray();
            var stillMissing = await MissingChunks(tenant, id).Where(chunk => batchIds.Contains(chunk.Id))
                .Select(chunk => chunk.Id).ToArrayAsync(token).ConfigureAwait(false);
            db.IndexPassages.AddRange(prepared.Where(item => stillMissing.Contains(item.ChunkId)));
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            return stillMissing.Length;
        }, ct).ConfigureAwait(false);
    }

    internal async Task SwitchAsync(Guid id, Guid? expectedActive, bool rollback, CancellationToken ct)
    {
        string tenant = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        var observed = await RequireGenerationAsync(tenant, id, ct).ConfigureAwait(false);
        await RequireProviderAsync(profiles.Resolve(observed), ct).ConfigureAwait(false);
        _ = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        await KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, async token =>
        {
            var head = await db.IndexHeads.SingleOrDefaultAsync(row => row.TenantId == tenant, token).ConfigureAwait(false);
            var generation = await db.IndexGenerations.SingleOrDefaultAsync(
                row => row.TenantId == tenant && row.Id == id, token).ConfigureAwait(false) ?? throw new NotFoundException();
            if (head?.GenerationId == id) return;
            if (head?.GenerationId != expectedActive)
                throw KnowledgeValidation.Conflict("The active index changed. Reload its status before switching.");
            if (generation.Published != rollback)
                throw KnowledgeValidation.Conflict(rollback ? "Select a previously active generation." : "Select a staged generation.");
            await RequireBoundedCorpusAsync(tenant, token).ConfigureAwait(false);
            if (await MissingChunks(tenant, id).AnyAsync(token).ConfigureAwait(false))
                throw KnowledgeValidation.Conflict("This generation does not cover the current corpus.");
            generation.Published = true;
            if (head is null)
                db.IndexHeads.Add(new KnowledgeIndexHead { TenantId = tenant, GenerationId = id });
            else
                head.GenerationId = id;
            await db.SaveChangesAsync(token).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    internal async Task DeleteInactiveAsync(Guid id, CancellationToken ct)
    {
        string tenant = await RequireIndexOperatorAsync(ct).ConfigureAwait(false);
        await KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, async token =>
        {
            var generation = await db.IndexGenerations.SingleOrDefaultAsync(
                row => row.TenantId == tenant && row.Id == id, token).ConfigureAwait(false) ?? throw new NotFoundException();
            if (await ReadHeadAsync(tenant, token).ConfigureAwait(false) == id)
                throw KnowledgeValidation.Conflict("The active index cannot be removed.");
            db.IndexGenerations.Remove(generation);
            await db.SaveChangesAsync(token).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    private async Task<string> RequireIndexOperatorAsync(CancellationToken ct)
    {
        string tenant = access.RequireIndexOperator();
        string actor = access.Actor.ToString();
        var assigned = await userRoles.GetUserRolesAsync(actor, ct).ConfigureAwait(false);
        if (!assigned.Exists(role => role.Enabled && string.Equals(role.RoleName, RoleConstants.Admin, StringComparison.Ordinal)))
        {
            var inherited = await groupRoles.GetUserGroupRolesAsync(actor, ct).ConfigureAwait(false);
            if (!inherited.Contains(RoleConstants.Admin, StringComparer.Ordinal)) throw new ForbiddenException();
        }
        return tenant;
    }

    private Task<Guid?> ReadHeadAsync(string tenant, CancellationToken ct)
        => db.IndexHeads.Where(row => row.TenantId == tenant).Select(row => (Guid?)row.GenerationId).SingleOrDefaultAsync(ct);

    private async Task<KnowledgeIndexGeneration> RequireGenerationAsync(string tenant, Guid id, CancellationToken ct)
        => await db.IndexGenerations.AsNoTracking().SingleOrDefaultAsync(
            row => row.TenantId == tenant && row.Id == id, ct).ConfigureAwait(false) ?? throw new NotFoundException();

    private static async Task RequireProviderAsync(KnowledgeIndexProfiles.IndexProfile profile, CancellationToken ct)
    {
        if (!await profile.Client.IsAvailableAsync(ct).ConfigureAwait(false))
            throw KnowledgeValidation.Unavailable("The pinned embedding profile is unavailable.");
    }

    private IQueryable<IndexSource> CurrentChunks(string tenant)
        => from chunk in db.Chunks.AsNoTracking()
           join document in db.Documents.AsNoTracking()
               on new { chunk.TenantId, Id = chunk.DocumentId } equals new { document.TenantId, document.Id }
           where chunk.TenantId == tenant && chunk.DocumentVersion == document.Version
           select new IndexSource { Id = chunk.Id, Title = document.Title, Text = chunk.Text };

    private IQueryable<IndexSource> MissingChunks(string tenant, Guid id)
        => CurrentChunks(tenant).Where(chunk => !db.IndexPassages.Any(
            row => row.TenantId == tenant && row.GenerationId == id && row.ChunkId == chunk.Id));

    private async Task RequireBoundedCorpusAsync(string tenant, CancellationToken ct)
    {
        if (await CurrentChunks(tenant).Select(chunk => chunk.Id).Take(MaximumChunks + 1).CountAsync(ct).ConfigureAwait(false) > MaximumChunks)
            throw KnowledgeValidation.Conflict("The tenant corpus exceeds the supported durable index size.");
    }

    private sealed class IndexSource
    {
        public Guid Id { get; init; }
        public required string Title { get; init; }
        public required string Text { get; init; }
    }
}

internal sealed class KnowledgeIndexAdmission : IDisposable
{
    internal SemaphoreSlim Gate { get; } = new(1);

    public void Dispose() => Gate.Dispose();
}

internal sealed record IndexStatus(Guid? ActiveGenerationId, int CurrentChunks, IReadOnlyList<IndexGenerationStatus> Generations,
    IReadOnlyList<IndexSlotStatus> ConfiguredProfiles);
internal sealed record IndexSlotStatus(string Slot, string ArtifactSha256, int Dimensions);
internal sealed record IndexGenerationStatus(Guid Id, string ArtifactSha256, int Dimensions, DateTimeOffset CreatedOnUtc,
    bool PreviouslyActive, bool ProfileConfigured, int IndexedChunks);