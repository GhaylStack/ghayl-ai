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

    public async Task<DocumentDetailDto> ReadAsync(Guid documentId, int? version, CancellationToken ct)
    {
        var document = await access.RequireDocumentAsync(documentId, false, ct).ConfigureAwait(false);
        if (version is not null && version != document.Version) throw new NotFoundException();
        var sections = await db.Chunks.AsNoTracking().Where(c => c.DocumentId == documentId && c.DocumentVersion == document.Version)
            .OrderBy(c => c.Ordinal).Select(c => new SectionDto(c.Id, c.Text, c.PageNumber, c.Section, c.Ordinal))
            .ToArrayAsync(ct).ConfigureAwait(false);
        return new(document.Id, document.CollectionId, document.Title, document.FileName, document.ContentType,
            document.Version, "ready", sections.Length, document.CreatedOnUtc, sections);
    }

    public async Task<DocumentDto> AddTextAsync(Guid collectionId, TextDocumentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        string title = KnowledgeValidation.RequiredText(request.Title, 240, "Title");
        var sections = extractor.ExtractText(request.Text);
        return await PersistAsync(collectionId, request.DocumentId, title, "pasted-text.txt", "text/plain", sections, ct).ConfigureAwait(false);
    }

    public async Task<DocumentDto> UploadAsync(Guid collectionId, Stream stream, string fileName, string? title, Guid? documentId, CancellationToken ct)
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
            _ => "text/plain",
        };
        return await PersistAsync(collectionId, documentId, safeTitle, safeName, contentType, sections, ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid documentId, CancellationToken ct)
    {
        var document = await access.RequireDocumentAsync(documentId, true, ct).ConfigureAwait(false);
        await KnowledgeHistory.StageDocumentPurgeAsync(db, new HashSet<Guid> { documentId }, ct).ConfigureAwait(false);
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private async Task<DocumentDto> PersistAsync(Guid collectionId, Guid? documentId, string title, string fileName,
        string contentType, IReadOnlyList<ExtractedSection> sections, CancellationToken ct)
    {
        // Recheck ownership after potentially expensive parsing, before any document is saved.
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        KnowledgeDocument document;
        if (documentId is { } id)
        {
            document = await access.RequireDocumentAsync(id, true, ct).ConfigureAwait(false);
            if (document.CollectionId != collectionId) throw new NotFoundException();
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

