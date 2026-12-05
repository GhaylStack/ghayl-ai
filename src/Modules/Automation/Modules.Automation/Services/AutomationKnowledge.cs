using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;

namespace GhaylAI.Modules.Automation.Services;

public interface IAutomationKnowledge
{
    Task EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct);
    Task<DocumentDetailDto> ReadDocumentAsync(Guid id, int? version, CancellationToken ct);
    Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken ct);
    Task<AnswerDto> AskAsync(AskRequest request, CancellationToken ct);
    Task<ConversationDetailDto> ReadConversationAsync(Guid id, CancellationToken ct);
    Task<DocumentDto> ImportAsync(Guid collectionId, Stream stream, string fileName, Guid? documentId, CancellationToken ct);
}

public sealed class AutomationKnowledge(AutomationAccess access, KnowledgeCollections collections, KnowledgeDocuments documents,
    IKnowledgeRetriever retriever, KnowledgeAssistant assistant, KnowledgeDbContext knowledgeDb) : IAutomationKnowledge
{
    private async Task FreshReadAsync(CancellationToken ct)
    {
        await access.RequireAsync(KnowledgePermissions.Read, ct).ConfigureAwait(false);
        // A workflow is longer-lived than an ordinary API request. Do not reuse tracked ACL/version state across steps.
        knowledgeDb.ChangeTracker.Clear();
    }

    public async Task EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct)
    {
        await FreshReadAsync(ct).ConfigureAwait(false);
        if (manage) await access.RequireAsync(KnowledgePermissions.Manage, ct).ConfigureAwait(false);
        var collection = (await collections.ListAsync(ct).ConfigureAwait(false)).SingleOrDefault(c => c.Id == id)
            ?? throw new NotFoundException();
        if (manage && !collection.CanManage) throw new ForbiddenException();
    }

    public async Task<DocumentDetailDto> ReadDocumentAsync(Guid id, int? version, CancellationToken ct)
    {
        await FreshReadAsync(ct).ConfigureAwait(false);
        return await documents.ReadAsync(id, version, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken ct)
    {
        await FreshReadAsync(ct).ConfigureAwait(false);
        return await retriever.RetrieveAsync(request, ct).ConfigureAwait(false);
    }

    public async Task<AnswerDto> AskAsync(AskRequest request, CancellationToken ct)
    {
        await FreshReadAsync(ct).ConfigureAwait(false);
        await access.RequireAsync(KnowledgePermissions.Ask, ct).ConfigureAwait(false);
        return await assistant.AskAsync(request, ct).ConfigureAwait(false);
    }

    public async Task<ConversationDetailDto> ReadConversationAsync(Guid id, CancellationToken ct)
    {
        await FreshReadAsync(ct).ConfigureAwait(false);
        return await assistant.ReadConversationAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<DocumentDto> ImportAsync(Guid collectionId, Stream stream, string fileName, Guid? documentId, CancellationToken ct)
    {
        await EnsureCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        return await documents.UploadAsync(collectionId, stream, fileName, null, documentId, ct).ConfigureAwait(false);
    }
}
