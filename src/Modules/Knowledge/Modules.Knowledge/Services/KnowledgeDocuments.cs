using System.Security.Cryptography;
using System.Text;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeDocuments(KnowledgeDbContext db, KnowledgeAccess access, DocumentExtractor extractor, TimeProvider clock)
{
    public async Task<IReadOnlyList<DocumentDto>> ListAsync(Guid collectionId, CancellationToken ct)
    {
        await access.RequireCollectionAsync(collectionId, false, ct).ConfigureAwait(false);
        return await access.ReadableDocuments().AsNoTracking().Where(d => d.CollectionId == collectionId)
            .OrderByDescending(d => d.UpdatedOnUtc).Select(d => new DocumentDto(d.Id, d.CollectionId, d.Title, d.FileName,
                d.ContentType, d.Version, "ready", db.Chunks.Count(c => c.DocumentId == d.Id), d.CreatedOnUtc))
            .ToArrayAsync(ct).ConfigureAwait(false);
    }

    public Task<DocumentDetailDto> ReadAsync(Guid documentId, int? version, CancellationToken ct)
        => access.ReadSourceAsync(documentId, version, null, ct);

    public Task<DocumentDto> AddTextAsync(Guid collectionId, TextDocumentRequest request, CancellationToken ct)
        => AddTextCoreAsync(collectionId, request, null, ct);

    public Task<DocumentDto> ImportOwnerOnlyTextAsync(Guid collectionId, int revision, TextDocumentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (revision < 1 || request.DocumentId is not null || request.ExpectedVersion is not null)
            throw KnowledgeValidation.Invalid("Private imports require a collection revision and create a new document.");
        return AddTextCoreAsync(collectionId, request, async token =>
        {
            // PersistAsync invokes this under the same tenant lock as collection ACL changes.
            // Query the database directly because the initial authorization may have tracked an old revision.
            Guid owner = access.Actor;
            if (!await access.ReadableCollections().AnyAsync(c => c.Id == collectionId && c.OwnerId == owner &&
                c.Revision == revision && c.Visibility == "private" && !db.Members.Any(m => m.CollectionId == c.Id), token).ConfigureAwait(false))
                throw KnowledgeValidation.Conflict("Choose an unchanged private collection with no shared members.");
        }, ct);
    }

    private async Task<DocumentDto> AddTextCoreAsync(Guid collectionId, TextDocumentRequest request,
        Func<CancellationToken, Task>? authorizeWrite, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        string title = KnowledgeValidation.RequiredText(request.Title, 240, "Title");
        var sections = extractor.ExtractText(request.Text);
        return await PersistAsync(collectionId, request.DocumentId, title, "pasted-text.txt", "text/plain", sections, request.ExpectedVersion, authorizeWrite, ct).ConfigureAwait(false);
    }

    public Task<DocumentDto> UploadAsync(Guid collectionId, Stream stream, string fileName, string? title, Guid? documentId, CancellationToken ct) =>
        UploadAsync(collectionId, stream, fileName, title, documentId, null, ct);

    public Task<DocumentDto> UploadAsync(Guid collectionId, Stream stream, string fileName, string? title, Guid? documentId,
        int? expectedVersion, CancellationToken ct) => UploadAsync(collectionId, stream, fileName, title, documentId, expectedVersion, null, ct);

    internal async Task<DocumentDto> UploadAsync(Guid collectionId, Stream stream, string fileName, string? title, Guid? documentId,
        int? expectedVersion, Func<CancellationToken, Task>? authorizeWrite, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        string safeName = Path.GetFileName(fileName.Replace('\\', '/'));
        safeName = KnowledgeValidation.RequiredText(safeName, 240, "File name");
        string safeTitle = KnowledgeValidation.RequiredText(string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(safeName) : title, 240, "Title");
        var sections = await extractor.ExtractAsync(stream, safeName, ct).ConfigureAwait(false);
        string contentType = Path.GetExtension(safeName).ToUpperInvariant() switch
        {
            ".DOCX" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".MD" => "text/markdown",
            ".PDF" => "application/pdf",
            ".PNG" => "image/png",
            ".JPG" or ".JPEG" => "image/jpeg",
            _ => "text/plain",
        };
        return await PersistAsync(collectionId, documentId, safeTitle, safeName, contentType, sections, expectedVersion, authorizeWrite, ct).ConfigureAwait(false);
    }

    public Task DeleteAsync(Guid documentId, CancellationToken ct)
        => KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, token => DeleteSourceAsync(documentId, token), ct);

    private async Task DeleteSourceAsync(Guid documentId, CancellationToken ct)
    {
        var document = await access.RequireDocumentAsync(documentId, true, ct).ConfigureAwait(false);
        await KnowledgeHistory.StageDocumentPurgeAsync(db, new HashSet<Guid> { documentId }, ct).ConfigureAwait(false);
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private Task<DocumentDto> PersistAsync(Guid collectionId, Guid? documentId, string title, string fileName,
        string contentType, IReadOnlyList<ExtractedSection> sections, int? expectedVersion, Func<CancellationToken, Task>? authorizeWrite, CancellationToken ct)
        => KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access,
            token => SaveSourceAsync(collectionId, documentId, title, fileName, contentType, sections, expectedVersion, authorizeWrite, token), ct);

    private async Task<DocumentDto> SaveSourceAsync(Guid collectionId, Guid? documentId, string title, string fileName,
        string contentType, IReadOnlyList<ExtractedSection> sections, int? expectedVersion, Func<CancellationToken, Task>? authorizeWrite, CancellationToken ct)
    {
        // Recheck ownership after potentially expensive parsing, before any document is saved.
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        if (expectedVersion is < 1) throw KnowledgeValidation.Invalid("ExpectedVersion must be a positive integer.");
        KnowledgeDocument document;
        if (documentId is { } id)
        {
            document = await access.RequireDocumentAsync(id, true, ct).ConfigureAwait(false);
            if (document.CollectionId != collectionId) throw new NotFoundException();
            // Query the current version even if this context already tracks an older document.
            // Keep this before history erasure or any document/chunk mutation; the concurrency
            // token still protects a publication racing with the subsequent SaveChanges.
            if (expectedVersion is { } expected && !await access.ReadableDocuments()
                .AnyAsync(d => d.Id == id && d.Version == expected, ct).ConfigureAwait(false))
                throw KnowledgeValidation.Conflict("The document changed while it was being replaced. Reload it and retry.");
            await KnowledgeHistory.StageDocumentPurgeAsync(db, new HashSet<Guid> { id }, ct).ConfigureAwait(false);
            db.Chunks.RemoveRange(await db.Chunks.Where(c => c.DocumentId == id).ToListAsync(ct).ConfigureAwait(false));
            document.Version++;
        }
        else
        {
            document = new KnowledgeDocument { TenantId = access.RequireTenant(), CollectionId = collectionId, CreatedOnUtc = clock.GetUtcNow() };
            db.Documents.Add(document);
        }
        document.Title = title;
        document.FileName = fileName;
        document.ContentType = contentType;
        document.UpdatedOnUtc = clock.GetUtcNow();
        document.ContentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', sections.Select(s => s.Text)))));
        for (int ordinal = 0; ordinal < sections.Count; ordinal++)
        {
            var section = sections[ordinal];
            db.Chunks.Add(new KnowledgeChunk
            {
                TenantId = access.RequireTenant(), DocumentId = document.Id, DocumentVersion = document.Version,
                Ordinal = ordinal, Text = section.Text, PageNumber = section.PageNumber, Section = section.Section,
            });
        }
        try
        {
            if (authorizeWrite is not null) await authorizeWrite(ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw KnowledgeValidation.Conflict("The document changed while it was being replaced. Reload it and retry.");
        }
        return new(document.Id, document.CollectionId, document.Title, document.FileName, document.ContentType,
            document.Version, "ready", sections.Count, document.CreatedOnUtc);
    }
}

