#nullable enable

using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed partial class KnowledgeCollections : IKnowledgeCollectionGate
{
    async Task IKnowledgeCollectionGate.EnsureCollectionAsync(Guid id, bool manage, CancellationToken ct)
    {
        var collections = await ListAsync(ct).ConfigureAwait(false);
        bool? canManage = null;

        // Finish checking uniqueness before deciding either access level.
        for (var index = 0; index < collections.Count; index++)
        {
            var collection = collections[index];
            if (collection.Id != id)
                continue;

            if (canManage.HasValue)
                throw new InvalidOperationException("The collection view contains a duplicate identifier.");

            canManage = collection.CanManage;
        }

        if (!canManage.HasValue)
            throw new NotFoundException();

        if (manage && !canManage.Value)
            throw new ForbiddenException();
    }
}

public sealed partial class KnowledgeDocuments : IKnowledgeDocumentOperations
{
    Task<DocumentDto> IKnowledgeDocumentOperations.ImportAsync(
        Guid collectionId, Stream stream, string fileName, Guid? documentId, CancellationToken ct)
        => UploadAsync(collectionId, stream, fileName, null, documentId, ct);
}

internal sealed class WorkflowUploadLimit : IOptions<IKnowledgeUploadLimit>, IKnowledgeUploadLimit
{
    private readonly IOptions<KnowledgeOptions> _source;

    public WorkflowUploadLimit(IOptions<KnowledgeOptions> source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public IKnowledgeUploadLimit Value => this;

    long IKnowledgeUploadLimit.MaxUploadBytes => _source.Value.MaxUploadBytes;
}
