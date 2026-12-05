using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeAccess(KnowledgeDbContext db, ICurrentUser caller)
{
    public Guid Actor => caller.GetUserId();

    public string RequireTenant() => caller.IsAuthenticated() && Actor != Guid.Empty && db.TenantInfo?.Id is { } tenant && !string.IsNullOrWhiteSpace(tenant) &&
        string.Equals(caller.GetTenant(), tenant, StringComparison.Ordinal)
            ? tenant : throw new ForbiddenException();

    internal IQueryable<KnowledgeCollectionRecord> ReadableCollections()
    {
        string tenant = RequireTenant();
        Guid actor = Actor;
        return db.Collections.Where(c => c.TenantId == tenant && (c.OwnerId == actor || c.Visibility == "tenant" ||
            db.Members.Any(m => m.TenantId == tenant && m.CollectionId == c.Id && m.UserId == actor)));
    }

    internal IQueryable<KnowledgeDocument> ReadableDocuments()
    {
        var collections = ReadableCollections().Select(c => c.Id);
        return db.Documents.Where(d => collections.Contains(d.CollectionId));
    }

    internal async Task<KnowledgeCollectionRecord> RequireCollectionAsync(Guid id, bool manage, CancellationToken ct)
    {
        var collection = await ReadableCollections().SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (manage && collection.OwnerId != Actor) throw new ForbiddenException();
        return collection;
    }

    internal async Task<KnowledgeDocument> RequireDocumentAsync(Guid id, bool manage, CancellationToken ct)
    {
        var document = await ReadableDocuments().SingleOrDefaultAsync(d => d.Id == id, ct).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (manage) await RequireCollectionAsync(document.CollectionId, true, ct).ConfigureAwait(false);
        return document;
    }

    internal async Task<bool> CanReadCitationAsync(Guid documentId, int version, Guid chunkId, CancellationToken ct)
    {
        return await ReadableDocuments().AnyAsync(d => d.Id == documentId && d.Version == version, ct).ConfigureAwait(false) &&
            await db.Chunks.AnyAsync(c => c.Id == chunkId && c.DocumentId == documentId && c.DocumentVersion == version, ct)
                .ConfigureAwait(false);
    }
}

