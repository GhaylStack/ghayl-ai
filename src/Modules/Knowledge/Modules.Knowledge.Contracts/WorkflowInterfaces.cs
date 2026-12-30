#nullable enable

using System.Data.Common;

namespace GhaylAI.Modules.Knowledge.Contracts;

public interface IKnowledgeCollectionGate
{
    Task EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct);
}

public interface IKnowledgeDocumentOperations
{
    Task<DocumentDetailDto> ReadAsync(Guid documentId, int? version, CancellationToken ct);

    Task<DocumentDto> ImportAsync(
        Guid collectionId,
        Stream stream,
        string fileName,
        Guid? documentId,
        CancellationToken ct);
}

public interface IKnowledgeConversationOperations
{
    Task<AnswerDto> AskAsync(AskRequest request, CancellationToken ct);

    Task<ConversationDetailDto> ReadConversationAsync(Guid id, CancellationToken ct);
}

public interface IKnowledgeWorkflowSession
{
    void RefreshReadState();

    // The caller owns the transaction. Disposing the lease ends only the enlistment.
    ValueTask<IAsyncDisposable> JoinImportAsync(DbTransaction transaction, CancellationToken ct);
}

public interface IKnowledgeUploadLimit
{
    long MaxUploadBytes { get; }
}

public static class KnowledgePermissionIds
{
    public const string Read = "Permissions.Knowledge.Read";
    public const string Manage = "Permissions.Knowledge.Manage";
    public const string Ask = "Permissions.Knowledge.Ask";
}
