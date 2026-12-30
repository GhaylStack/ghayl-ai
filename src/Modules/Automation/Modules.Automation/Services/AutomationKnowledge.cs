#nullable enable

using GhaylAI.Modules.Knowledge.Contracts;
using IKnowledgeRetriever = GhaylAI.Modules.Knowledge.Services.IKnowledgeRetriever;

namespace GhaylAI.Modules.Automation.Services;

public interface IAutomationKnowledge
{
    Task EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct);

    Task<DocumentDetailDto> ReadDocumentAsync(Guid id, int? version, CancellationToken ct);

    Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken ct);

    Task<AnswerDto> AskAsync(AskRequest request, CancellationToken ct);

    Task<ConversationDetailDto> ReadConversationAsync(Guid id, CancellationToken ct);

    Task<DocumentDto> ImportAsync(
        Guid collectionId,
        Stream stream,
        string fileName,
        Guid? documentId,
        CancellationToken ct);
}

public sealed class AutomationKnowledge(
    AutomationAccess access,
    IKnowledgeCollectionGate collections,
    IKnowledgeDocumentOperations documents,
    IKnowledgeRetriever retriever,
    IKnowledgeConversationOperations assistant,
    IKnowledgeWorkflowSession knowledgeDb) : IAutomationKnowledge
{
    public async Task EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct)
    {
        await RequireReadAndRefreshAsync(ct).ConfigureAwait(false);
        if (manage)
        {
            await access.RequireAsync(KnowledgePermissionIds.Manage, ct).ConfigureAwait(false);
        }

        await collections.EnsureCollectionAsync(id, manage, ct).ConfigureAwait(false);
    }

    public async Task<DocumentDetailDto> ReadDocumentAsync(Guid id, int? version, CancellationToken ct)
    {
        await RequireReadAndRefreshAsync(ct).ConfigureAwait(false);
        return await documents.ReadAsync(id, version, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken ct)
    {
        await RequireReadAndRefreshAsync(ct).ConfigureAwait(false);
        return await retriever.RetrieveAsync(request, ct).ConfigureAwait(false);
    }

    public async Task<AnswerDto> AskAsync(AskRequest request, CancellationToken ct)
    {
        await RequireReadAndRefreshAsync(ct).ConfigureAwait(false);
        await access.RequireAsync(KnowledgePermissionIds.Ask, ct).ConfigureAwait(false);
        return await assistant.AskAsync(request, ct).ConfigureAwait(false);
    }

    public async Task<ConversationDetailDto> ReadConversationAsync(Guid id, CancellationToken ct)
    {
        await RequireReadAndRefreshAsync(ct).ConfigureAwait(false);
        return await assistant.ReadConversationAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<DocumentDto> ImportAsync(
        Guid collectionId,
        Stream stream,
        string fileName,
        Guid? documentId,
        CancellationToken ct)
    {
        await EnsureCollectionAsync(collectionId, manage: true, ct).ConfigureAwait(false);
        return await documents.ImportAsync(collectionId, stream, fileName, documentId, ct).ConfigureAwait(false);
    }

    private async Task RequireReadAndRefreshAsync(CancellationToken ct)
    {
        await access.RequireAsync(KnowledgePermissionIds.Read, ct).ConfigureAwait(false);
        knowledgeDb.RefreshReadState();
    }
}
