using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeAccess(KnowledgeDbContext db, ICurrentUser caller)
{
    public Guid Actor => caller.GetUserId();

    // A proxy session cannot supply either of the two independent review identities.
    internal bool IsDirectActor => caller.GetUserClaims() is { } claims &&
        !claims.Any(claim => claim.Type is ClaimConstants.ActorSubject or ClaimConstants.ActorTenant);

    public string RequireTenant() => caller.IsAuthenticated() && Actor != Guid.Empty && db.TenantInfo?.Id is { } tenant && !string.IsNullOrWhiteSpace(tenant) &&
        string.Equals(caller.GetTenant(), tenant, StringComparison.Ordinal)
            ? tenant : throw new ForbiddenException();

    internal string RequireIndexOperator() => caller.IsInRole(RoleConstants.Admin)
        ? RequireTenant() : throw new ForbiddenException();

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

    // Read the current grant, revision, metadata and ordered sections in one statement.
    // A tracked document from an earlier workflow step may describe an obsolete revision.
    internal async Task<DocumentDetailDto> ReadSourceAsync(Guid documentId, int? version, Guid? collectionId, CancellationToken ct)
    {
        var documents = ReadableDocuments().AsNoTracking().Where(d => d.Id == documentId);
        if (version is { } requestedVersion) documents = documents.Where(d => d.Version == requestedVersion);
        if (collectionId is { } requestedCollection) documents = documents.Where(d => d.CollectionId == requestedCollection);

        var source = await documents.AsSingleQuery().Select(d => new
        {
            d.Id, d.CollectionId, d.Title, d.FileName, d.ContentType, d.Version, d.CreatedOnUtc,
            Sections = db.Chunks.Where(c => c.DocumentId == d.Id && c.DocumentVersion == d.Version)
                .OrderBy(c => c.Ordinal)
                .Select(c => new SectionDto(c.Id, c.Text, c.PageNumber, c.Section, c.Ordinal)).ToArray(),
        }).SingleOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException();

        return new(source.Id, source.CollectionId, source.Title, source.FileName, source.ContentType,
            source.Version, "ready", source.Sections.Length, source.CreatedOnUtc, source.Sections);
    }

    internal Task<bool> CanReadCitationAsync(Guid documentId, int version, Guid chunkId, CancellationToken ct)
    {
        return ReadableDocuments().AnyAsync(d => d.Id == documentId && d.Version == version &&
            db.Chunks.Any(c => c.Id == chunkId && c.DocumentId == d.Id && c.DocumentVersion == d.Version), ct);
    }
}

